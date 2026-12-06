using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Application.Features.StrongsStats;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Tests.Features;

public class StrongsSummaryServiceTests
{
    private readonly IStrongsLexiconRepository _lexicon = Substitute.For<IStrongsLexiconRepository>();
    private readonly IStrongsStatsRepository _stats = Substitute.For<IStrongsStatsRepository>();
    private readonly IStatsRefreshStatus _refreshStatus = Substitute.For<IStatsRefreshStatus>();
    private readonly IStrongsCompositionRepository _composition = Substitute.For<IStrongsCompositionRepository>();
    private readonly IStrongsGermanTextRepository _germanTexts = Substitute.For<IStrongsGermanTextRepository>();
    private readonly StrongsSummaryService _sut;

    public StrongsSummaryServiceTests()
    {
        _composition.GetConfirmedAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(StrongsCompositionSet.Empty);
        _germanTexts.GetByKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([]);
        _sut = new StrongsSummaryService(_lexicon, _stats, _refreshStatus, _composition, _germanTexts);
    }

    private static readonly DateTime StatsAt = new(2026, 11, 13, 8, 0, 0, DateTimeKind.Utc);

    private void GivenSnapshot(params SnapshotStrongsRow[] rows)
    {
        _stats.GetSnapshotRefreshedAtAsync(Arg.Any<CancellationToken>()).Returns(StatsAt);
        _stats.GetSnapshotStrongsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(rows);
    }

    private void GivenEntries(params LexiconEntry[] entries)
    {
        _lexicon.GetEntriesAsync(Arg.Any<StrongsNumber>(), Arg.Any<CancellationToken>()).Returns(entries);
    }

    private void GivenBooks(params StrongsBookCountRow[] rows)
    {
        _stats.GetBookCountsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(rows);
    }

    private static LexiconEntry Entry(int number, string? extra, string word = "λέγω", string gloss = "say", int languageId = 2)
    {
        return new LexiconEntry { LanguageId = languageId, Number = number, Extra = extra, OriginalWord = word, Transliteration = "legō", Gloss = gloss };
    }

    [Fact]
    public async Task Totals_AreSummedFromByBook_AndUnmappedIsTheRest()
    {
        GivenEntries(Entry(1577, null, "ἐκκλησία", "assembly"));
        GivenBooks(
            new StrongsBookCountRow { BibleBookId = 44, Count = 23, VerseCount = 22 },
            new StrongsBookCountRow { BibleBookId = 45, Count = 7, VerseCount = 7 });
        _stats.GetMappedCountAsync(Arg.Any<IReadOnlyList<string>>(), false, Arg.Any<CancellationToken>()).Returns(28);
        _stats.GetRenderingsAsync(Arg.Any<IReadOnlyList<string>>(), false, Arg.Any<CancellationToken>())
            .Returns([new StrongsRenderingRow { Word = "Versammlung", Key = "versammlung", Count = 28 }]);

        var result = await _sut.GetAsync("g1577");

        result.Status.ShouldBe(StrongsSummaryStatus.Ok);
        var r = result.Response!;
        r.Strongs.ShouldBe("G1577");
        r.Language.ShouldBe("greek");
        r.Lemma.ShouldBe("ἐκκλησία");
        r.Gloss.ShouldBe("assembly");
        r.OccurrenceCount.ShouldBe(30);
        r.VerseCount.ShouldBe(29);
        r.MappedCount.ShouldBe(28);
        r.UnmappedCount.ShouldBe(2);
        r.ByBook.Select(b => b.BibleBookId).ShouldBe([44, 45]);
        r.Renderings.Single().Key.ShouldBe("versammlung");
        r.Variants.ShouldBeNull();
    }

    [Fact]
    public async Task SingleKey_DoesNotQueryKeyCounts()
    {
        GivenEntries(Entry(1577, null));
        GivenBooks(new StrongsBookCountRow { BibleBookId = 44, Count = 1, VerseCount = 1 });

        await _sut.GetAsync("G1577");

        await _stats.DidNotReceive().GetKeyCountsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeveralKeys_ListVariantsIncludingThoseWithoutHits_AndJoinGlosses()
    {
        GivenEntries(Entry(3004, "G", "λέγω", "say"), Entry(3004, "H", "λέγω", "tell"), Entry(3004, "I", "λέγω", "say"));
        GivenBooks(new StrongsBookCountRow { BibleBookId = 40, Count = 10, VerseCount = 9 });
        _stats.GetKeyCountsAsync(Arg.Any<IReadOnlyList<string>>(), false, Arg.Any<CancellationToken>())
            .Returns([new StrongsKeyCountRow { Strongs = "G3004G", Count = 6 }, new StrongsKeyCountRow { Strongs = "G3004H", Count = 4 }]);

        var r = (await _sut.GetAsync("G3004")).Response!;

        r.Gloss.ShouldBe("say; tell");
        r.Variants!.Select(v => (v.Strongs, v.Count)).ShouldBe([("G3004", 0), ("G3004G", 6), ("G3004H", 4), ("G3004I", 0)]);
        r.Variants[1].Lemma.ShouldBe("λέγω");
        r.Variants[0].Lemma.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData(6, 10, "aramaic")]
    [InlineData(5, 10, "hebrew")]
    [InlineData(0, 10, "hebrew")]
    public async Task Hebrew_IsAramaicOnlyWhenTheMajorityOfWordsIs(int aramaic, int count, string expected)
    {
        GivenEntries(Entry(426, null, "אֱלָהּ", "God", languageId: 0));
        GivenBooks(new StrongsBookCountRow { BibleBookId = 15, Count = count, VerseCount = count, AramaicCount = aramaic });

        (await _sut.GetAsync("H0426")).Response!.Language.ShouldBe(expected);
    }

    [Theory]
    [InlineData(1, "aramaic")]
    [InlineData(0, "hebrew")]
    public async Task Hebrew_WithoutOccurrences_FallsBackToTheLexiconLanguage(int languageId, string expected)
    {
        GivenEntries(Entry(9999, null, "x", "y", languageId));
        GivenBooks();

        var r = (await _sut.GetAsync("H9999")).Response!;

        r.Language.ShouldBe(expected);
        r.OccurrenceCount.ShouldBe(0);
        r.Renderings.ShouldBeEmpty();
        r.ByBook.ShouldBeEmpty();
    }

    [Fact]
    public async Task NoEntriesAndNoOccurrences_IsNotFound()
    {
        GivenEntries();
        GivenBooks();

        (await _sut.GetAsync("G9999")).Status.ShouldBe(StrongsSummaryStatus.NotFound);
    }

    [Fact]
    public async Task OccurrencesWithoutLexiconEntry_OmitTheHeaderFields()
    {
        GivenEntries();
        GivenBooks(new StrongsBookCountRow { BibleBookId = 40, Count = 2, VerseCount = 2 });

        var r = (await _sut.GetAsync("G9998")).Response!;

        r.Lemma.ShouldBeNull();
        r.Gloss.ShouldBeNull();
        r.UnmappedCount.ShouldBe(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("26")]
    [InlineData("X12")]
    public async Task InvalidStrongs_IsInvalid(string strongs)
    {
        (await _sut.GetAsync(strongs)).Status.ShouldBe(StrongsSummaryStatus.Invalid);
    }

    [Fact]
    public async Task NeverRefreshed_UsesTheLivePath_WithoutSnapshotFields()
    {
        GivenEntries(Entry(1577, null));
        GivenBooks(new StrongsBookCountRow { BibleBookId = 44, Count = 2, VerseCount = 2 });

        var r = (await _sut.GetAsync("G1577")).Response!;

        r.StatsRefreshedAt.ShouldBeNull();
        r.Renderings.ShouldAllBe(x => x.Pos == null);
        await _stats.DidNotReceive().GetSnapshotStrongsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Snapshot_SumsKeysAndBooks_AndKeepsOneRowPerLemmaAndPos()
    {
        GivenEntries(Entry(3004, "G", "λέγω", "say"), Entry(3004, "H", "λέγω", "tell"));
        GivenSnapshot(
            new SnapshotStrongsRow { Strongs = "G3004G", Occurrences = 6, MappedCount = 5, BookCounts = "[{\"b\":40,\"c\":4,\"v\":3},{\"b\":41,\"c\":2,\"v\":2}]" },
            new SnapshotStrongsRow { Strongs = "G3004H", Occurrences = 4, MappedCount = 4, BookCounts = "[{\"b\":40,\"c\":1,\"v\":1},{\"b\":42,\"c\":3,\"v\":3}]" });
        _stats.GetSnapshotRenderingsAsync(Arg.Any<IReadOnlyList<string>>(), false, Arg.Any<CancellationToken>()).Returns(
        [
            new SnapshotRenderingRow { Word = "sagen", Key = "sagen", Pos = "VERB", Count = 7 },
            new SnapshotRenderingRow { Word = "Sage", Key = "sage", Pos = "NOUN", Count = 1 },
            new SnapshotRenderingRow { Word = "Sage", Key = "sage", Pos = "VERB", Count = 1 }
        ]);
        _refreshStatus.IsRunning.Returns(false);

        var r = (await _sut.GetAsync("G3004")).Response!;

        r.OccurrenceCount.ShouldBe(10);
        r.MappedCount.ShouldBe(9);
        r.UnmappedCount.ShouldBe(1);
        r.VerseCount.ShouldBe(9);
        r.ByBook.Select(b => (b.BibleBookId, b.Count, b.VerseCount)).ShouldBe([(40, 5, 4), (41, 2, 2), (42, 3, 3)]);
        r.StatsRefreshedAt.ShouldBe(StatsAt);
        r.StatsRefreshing.ShouldBeFalse();
        r.Renderings.Select(x => (x.Key, x.Pos, x.Count)).ShouldBe([("sagen", "VERB", 7), ("sage", "NOUN", 1), ("sage", "VERB", 1)]);
        r.Variants!.ToDictionary(v => v.Strongs, v => v.Count).ShouldContainKeyAndValue("G3004G", 6);
        r.Variants!.Single(v => v.Strongs == "G3004H").Count.ShouldBe(4);
        await _stats.DidNotReceive().GetBookCountsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Snapshot_WithoutAnyRowAndWithoutLexicon_IsNotFound()
    {
        GivenEntries();
        GivenSnapshot();

        (await _sut.GetAsync("G9999")).Status.ShouldBe(StrongsSummaryStatus.NotFound);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StatsRefreshing_FollowsTheCoordinator(bool running)
    {
        GivenEntries(Entry(1577, null));
        GivenSnapshot(new SnapshotStrongsRow { Strongs = "G1577", Occurrences = 1, MappedCount = 1, BookCounts = "[{\"b\":44,\"c\":1,\"v\":1}]" });
        _refreshStatus.IsRunning.Returns(running);

        (await _sut.GetAsync("G1577")).Response!.StatsRefreshing.ShouldBe(running);
    }

    [Fact]
    public async Task StatsRefreshing_IsAlsoSetOnTheLivePath()
    {
        GivenEntries(Entry(1577, null));
        GivenBooks(new StrongsBookCountRow { BibleBookId = 44, Count = 1, VerseCount = 1 });
        _refreshStatus.IsRunning.Returns(true);

        (await _sut.GetAsync("G1577")).Response!.StatsRefreshing.ShouldBeTrue();
    }

    [Fact]
    public async Task Snapshot_HebrewLanguage_UsesTheLiveAramaicCount()
    {
        GivenEntries(Entry(426, null, "אֱלָהּ", "God", languageId: 0));
        GivenSnapshot(new SnapshotStrongsRow { Strongs = "H0426", Occurrences = 10, MappedCount = 10, BookCounts = "[{\"b\":27,\"c\":10,\"v\":9}]" });
        _stats.GetAramaicCountAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(9);

        (await _sut.GetAsync("H426")).Response!.Language.ShouldBe("aramaic");
    }

    [Fact]
    public async Task EntryWithoutCompositionData_IsUncheckedWithEmptyList()
    {
        GivenEntries(Entry(1577, null));
        GivenBooks(new StrongsBookCountRow { BibleBookId = 44, Count = 1, VerseCount = 1 });

        var r = (await _sut.GetAsync("G1577")).Response!;

        r.CompositionState.ShouldBe("unchecked");
        r.ComposedOf.ShouldBeEmpty();
    }

    [Fact]
    public async Task ConfirmedSet_IsReturnedInPositionOrderWithCounts_Live()
    {
        GivenEntries(Entry(1577, null));
        GivenBooks(new StrongsBookCountRow { BibleBookId = 44, Count = 1, VerseCount = 1 });
        GivenComposition();
        _stats.GetBookCountsAsync(Arg.Is<IReadOnlyList<string>>(k => k.Single() == "G1909"), false, Arg.Any<CancellationToken>())
            .Returns([new StrongsBookCountRow { BibleBookId = 44, Count = 9, VerseCount = 7 }, new StrongsBookCountRow { BibleBookId = 45, Count = 3, VerseCount = 2 }]);

        var r = (await _sut.GetAsync("G1577")).Response!;

        AssertComposition(r, 12, 9);
    }

    [Fact]
    public async Task ConfirmedSet_IsReturnedWithSnapshotCounts()
    {
        GivenEntries(Entry(1577, null));
        GivenSnapshot(new SnapshotStrongsRow { Strongs = "G1577", Occurrences = 5, BookCounts = "[{\"b\":44,\"c\":5,\"v\":4}]" });
        GivenComposition();
        _stats.GetSnapshotStrongsAsync(Arg.Is<IReadOnlyList<string>>(k => k.Single() == "G1909"), false, Arg.Any<CancellationToken>())
            .Returns([new SnapshotStrongsRow { Strongs = "G1909", Occurrences = 40, BookCounts = "[{\"b\":44,\"c\":30,\"v\":20},{\"b\":45,\"c\":10,\"v\":6}]" }]);

        var r = (await _sut.GetAsync("G1577")).Response!;

        AssertComposition(r, 40, 26);
    }

    private void GivenComposition()
    {
        var parts = new[]
        {
            new StrongsCompositionPartRow { ParentKey = "G1577", Position = 2, ComponentKey = "G1909", Kind = "stem", Hedged = true, Source = "human", Lemma = "ἐπί", Transliteration = "epi", Gloss = "upon" },
            new StrongsCompositionPartRow { ParentKey = "G1577", Position = 1, ComponentForm = "ἀ-", Kind = "prefix", Source = "text-parse" }
        };
        var checks = new[] { new StrongsCompositionCheckDbo { Key = "G1577", Status = StrongsComposition.Confirmed, Outcome = StrongsComposition.Links, Source = "human" } };
        _composition.GetConfirmedAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new StrongsCompositionSet(parts, checks));
    }

    private static void AssertComposition(Domain.WebApi.Elberfelder.GetStrongsSummary.GetStrongsSummaryResponse r, int occurrences, int verses)
    {
        r.CompositionState.ShouldBe("links");
        r.ComposedOf.Select(x => x.Position).ShouldBe([1, 2]);
        var form = r.ComposedOf[0];
        form.Form.ShouldBe("ἀ-");
        form.Strongs.ShouldBeNull();
        form.Hedged.ShouldBeNull();
        form.OccurrenceCount.ShouldBe(0);
        var stem = r.ComposedOf[1];
        stem.Strongs.ShouldBe("G1909");
        stem.Lemma.ShouldBe("ἐπί");
        stem.Hedged.ShouldBe(true);
        stem.Source.ShouldBe("human");
        stem.OccurrenceCount.ShouldBe(occurrences);
        stem.VerseCount.ShouldBe(verses);
    }

    // ---- German texts (roadmap 0036) ---------------------------------------------------------------------------------------------

    private static StrongsGermanTextDbo German(string key, string kind, string status, string text) =>
        new() { Key = key, Kind = kind, Status = status, Text = text, Source = "ai" };

    [Fact]
    public async Task Texts_LexiconOfTheEntry_AndDictionaryOfTheBaseNumber_ProposalsOnlyForMaintainers()
    {
        GivenEntries(new LexiconEntry { LanguageId = 0, Number = 1254, Extra = "A", OriginalWord = "בָּרָא", Transliteration = "bara", Gloss = "to create", Lexicon = "1) to create<br>1a) (Qal)" });
        GivenBooks();
        _germanTexts.GetByKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([
            German("H1254A", "lexicon", "proposed", "1) erschaffen"),
            German("H1254", "derivation", "approved", "eine Grundwurzel;"),
        ]);
        _germanTexts.GetDictionaryEntryAsync("H1254", Arg.Any<CancellationToken>())
            .Returns(new StrongsDictionaryEntry("H1254", "בָּרָא", "bârâʼ", "a primitive root;", "(absolutely) to create", "choose, create"));

        var pub = (await _sut.GetAsync("H1254A")).Response!;

        pub.LexiconText!.Key.ShouldBe("H1254A");
        pub.LexiconText.English.ShouldBe("1) to create\n1a) (Qal)");
        pub.LexiconText.German.ShouldBeNull();
        pub.Dictionary!.Key.ShouldBe("H1254");
        pub.Dictionary.Derivation!.German.ShouldBe("eine Grundwurzel;");
        pub.Dictionary.Derivation.GermanStatus.ShouldBe("approved");
        pub.Dictionary.KjvDef!.English.ShouldBe("choose, create");
        await _germanTexts.Received().GetByKeysAsync(Arg.Is<IReadOnlyCollection<string>>(k => k.SequenceEqual(new[] { "H1254A", "H1254" })), Arg.Any<CancellationToken>());

        var maintainer = (await _sut.GetAsync("H1254A", includeProposals: true)).Response!;

        maintainer.LexiconText!.German.ShouldBe("1) erschaffen");
        maintainer.LexiconText.GermanStatus.ShouldBe("proposed");
    }

    [Fact]
    public async Task Texts_ANumberWithSeveralVariants_HasNoLexiconText_ButTheDictionary()
    {
        GivenEntries(Entry(3004, "G", "λέγω", "say"), Entry(3004, "H", "λέγω", "tell"));
        GivenBooks();
        _germanTexts.GetDictionaryEntryAsync("G3004", Arg.Any<CancellationToken>()).Returns(new StrongsDictionaryEntry("G3004", "λέγω", "légō", null, "to lay forth", "say"));

        var r = (await _sut.GetAsync("G3004")).Response!;

        r.LexiconText.ShouldBeNull();
        r.Dictionary!.StrongsDef!.English.ShouldBe("to lay forth");
    }

    [Fact]
    public async Task Texts_WithoutDictionaryRow_ShowApprovedGermanDictionaryTextsAnyway()
    {
        GivenEntries(Entry(1521, null, "εἰσάγω", "to bring in"));
        GivenBooks();
        _germanTexts.GetByKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([German("G1521", "strongsDef", "approved", "hineinführen")]);

        var r = (await _sut.GetAsync("G1521")).Response!;

        r.LexiconText.ShouldBeNull();
        r.Dictionary!.StrongsDef!.German.ShouldBe("hineinführen");
        r.Dictionary.StrongsDef.English.ShouldBeNull();
        await _germanTexts.Received().GetByKeysAsync(Arg.Is<IReadOnlyCollection<string>>(k => k.SequenceEqual(new[] { "G1521" })), Arg.Any<CancellationToken>());
    }
}
