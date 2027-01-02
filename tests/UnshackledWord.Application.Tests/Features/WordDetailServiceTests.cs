using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Application.Features.VerseCounting;
using UnshackledWord.Application.Features.WordDetail;
using UnshackledWord.Domain.Models.BibleStructure.References;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Dbo.Step;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Tests.Features;

public class WordDetailServiceTests
{
    private static readonly DateTime Created = new(2026, 3, 14, 10, 0, 0, DateTimeKind.Utc);

    private readonly IWordDetailRepository _words = Substitute.For<IWordDetailRepository>();
    private readonly IHebrewMorphemeRepository _morphemes = Substitute.For<IHebrewMorphemeRepository>();
    private readonly IStrongsLexiconRepository _lexicon = Substitute.For<IStrongsLexiconRepository>();
    private readonly ITskRepository _tsk = Substitute.For<ITskRepository>();
    private readonly IGeoPlaceRepository _places = Substitute.For<IGeoPlaceRepository>();
    private readonly WordDetailService _sut;

    private static readonly IVerseCountingMapProvider CountingProvider = new VerseCountingMapProvider(_ => Task.FromResult<IReadOnlyList<VerseCountingRow>>([]));

    public WordDetailServiceTests()
    {
        _sut = new WordDetailService(_words, _morphemes, _lexicon, _tsk, CountingProvider, _places);
        _places.GetPlacesOfVerseAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _tsk.GetOutgoingAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        _words.GetCoMappedWordsAsync(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([]);
        _lexicon.GetEntriesAsync(Arg.Any<StrongsNumber>(), Arg.Any<CancellationToken>()).Returns([]);
        _words.GetOccurrenceCountAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(0);
        _words.GetRenderingsAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    private void GivenWord(int id, int bookId, string text, int position = 5, string? lemma = null)
    {
        _words.GetWordAsync(id, Arg.Any<CancellationToken>()).Returns(new ElbWordRow
        {
            Id = id, BibleBookId = bookId, Chapter = 1, Verse = 1, HebRefId = bookId * 1_000_000 + 1001, PositionInVerse = position, WordInContext = text, GermanLemma = lemma
        });
    }

    private void GivenGreek(int id, params GreekReadingRow[] rows)
    {
        _words.GetGreekReadingsAsync(id, Arg.Any<CancellationToken>()).Returns(rows);
    }

    private void GivenHebrew(int id, params HebrewReadingRow[] rows)
    {
        _words.GetHebrewReadingsAsync(id, Arg.Any<CancellationToken>()).Returns(rows);
    }

    private static GreekReadingRow Logos() => new()
    {
        StepWordId = 140005, PositionInVerse = 5, Original = "λόγος", Transliteration = "logos", Lemma = "λόγος",
        Strongs = "G3056", Gloss = "word", ContextGloss = "Word", MorphologyCode = "N-NSM", MappingCreatedAt = Created,
    };

    [Fact]
    public async Task GetAsync_UnknownId_ReturnsNull()
    {
        (await _sut.GetAsync(1)).ShouldBeNull();
        await _words.DidNotReceive().GetGreekReadingsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_NtWord_BuildsGreekReadingWithDecodedMorphologyAndLexicon()
    {
        GivenWord(26001, 43, "Wort", lemma: "Wort");
        GivenGreek(26001, Logos());
        _lexicon.GetEntriesAsync(Arg.Is<StrongsNumber>(s => s.Number == 3056), Arg.Any<CancellationToken>()).Returns([
            new LexiconEntry
            {
                LanguageId = (int)StrongsLanguage.Greek, Number = 3056, OriginalWord = "λόγος", Transliteration = "logos",
                Gloss = "word", Lexicon = "<b>a word</b><br/>spoken"
            }
        ]);

        var detail = await _sut.GetAsync(26001);

        detail.ShouldNotBeNull();
        detail.WordInContext.ShouldBe("Wort");
        detail.GermanLemma.ShouldBe("Wort");
        detail.IsAddedWord.ShouldBeNull();
        detail.Mapping!.Source.ShouldBe("ai");
        detail.Mapping.CreatedAt.ShouldBe("2026-03-14T10:00:00Z");
        detail.Mapping.Model.ShouldBeNull();
        detail.Hints.ShouldBeNull();
        var reading = detail.Readings.ShouldHaveSingleItem();
        reading.Language.ShouldBe("greek");
        reading.Strongs.ShouldBe("G3056");
        reading.Morphology!.Code.ShouldBe("N-NSM");
        reading.Morphology.PartOfSpeech.ShouldBe("noun");
        reading.Morphology.Case.ShouldBe("nominative");
        reading.Morphology.Description.ShouldBeNull();
        reading.Lexicon!.Definition.ShouldBe("a word spoken");
        reading.Lexicon.DefinitionTruncated.ShouldBeNull();
        reading.Morphemes.ShouldBeNull();
    }

    [Fact]
    public async Task GetAsync_NtWord_AddsOccurrenceCountAndTopRenderings()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());
        _words.GetOccurrenceCountAsync("G3056", false, Arg.Any<CancellationToken>()).Returns(137);
        _words.GetRenderingsAsync("G3056", false, 5, Arg.Any<CancellationToken>())
            .Returns([new RenderingRow { Word = "Wort", Count = 112 }, new RenderingRow { Word = "Rede", Count = 14 }]);

        var reading = (await _sut.GetAsync(26001))!.Readings.Single();

        reading.OccurrenceCount.ShouldBe(137);
        reading.Renderings!.Select(r => (r.Word, r.Count)).ShouldBe([("Wort", 112), ("Rede", 14)]);
    }

    [Fact]
    public async Task GetAsync_NoStatistics_OmitsCountAndRenderings()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());

        var reading = (await _sut.GetAsync(26001))!.Readings.Single();

        reading.OccurrenceCount.ShouldBeNull();
        reading.Renderings.ShouldBeNull();
    }

    [Fact]
    public async Task GetAsync_OtWord_QueriesHebrewStatistics()
    {
        GivenWord(500, 1, "Anfang");
        GivenHebrew(500, new HebrewReadingRow { StepWordId = 77, PositionInVerse = 1, Original = "בְּרֵאשִׁית", Strongs = "H7225G", MappingCreatedAt = Created });
        _words.GetOccurrenceCountAsync("H7225G", true, Arg.Any<CancellationToken>()).Returns(51);

        var reading = (await _sut.GetAsync(500))!.Readings.Single();

        reading.OccurrenceCount.ShouldBe(51);
    }

    [Fact]
    public async Task GetAsync_UndecodableGreekCode_FallsBackToStepDescription()
    {
        GivenWord(1, 43, "x");
        var row = new GreekReadingRow
        {
            StepWordId = 1, PositionInVerse = 1, Original = "α", Strongs = "G1", MorphologyCode = "Z-WEIRD",
            StepPartOfSpeech = "Particle", StepCase = "Genitive", MappingCreatedAt = Created
        };
        GivenGreek(1, row);

        var morphology = (await _sut.GetAsync(1))!.Readings.Single().Morphology!;

        morphology.PartOfSpeech.ShouldBeNull();
        morphology.Description.ShouldBe("Particle, Genitive");
    }

    [Fact]
    public async Task GetAsync_TwoReadings_AreSortedByOriginalPosition()
    {
        GivenWord(1, 43, "x");
        var late = new GreekReadingRow { StepWordId = 2, PositionInVerse = 9, Original = "β", Strongs = "G2", MappingCreatedAt = Created };
        var early = new GreekReadingRow { StepWordId = 1, PositionInVerse = 3, Original = "α", Strongs = "G1", MappingCreatedAt = Created };
        GivenGreek(1, late, early);

        var detail = await _sut.GetAsync(1);

        detail!.Readings.Select(r => r.StepWordId).ShouldBe([1, 2]);
    }

    [Fact]
    public async Task GetAsync_ManyReadingsAndUnclearPart_AddHints()
    {
        GivenWord(1, 43, "Der");
        GivenGreek(1,
            new GreekReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "α", Strongs = "G1", GermanWordPart = "*", MappingCreatedAt = Created },
            new GreekReadingRow { StepWordId = 2, PositionInVerse = 2, Original = "β", Strongs = "G2", MappingCreatedAt = Created },
            new GreekReadingRow { StepWordId = 3, PositionInVerse = 3, Original = "γ", Strongs = "G3", MappingCreatedAt = Created });

        var detail = await _sut.GetAsync(1);

        detail!.Hints.ShouldBe(["manyOriginals", "unclearWordPart"]);
    }

    [Fact]
    public async Task GetAsync_ProperNoun_AddsPersonWithCleanedNameAndBrief()
    {
        GivenWord(1, 44, "Paulus");
        GivenGreek(1, new GreekReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "Παῦλος", Strongs = "G3972G", MappingCreatedAt = Created });
        _words.GetNamedEntityAsync("G3972G", Arg.Any<CancellationToken>())
            .Returns(new NamedEntityRow { Kind = "person", Name = "a_sample_person", Brief = "A <b>sample</b>  brief." });

        var entity = (await _sut.GetAsync(1))!.Readings.Single().Entity;

        entity.ShouldNotBeNull();
        entity.Kind.ShouldBe("person");
        entity.Name.ShouldBe("a sample person");
        entity.Brief.ShouldBe("A sample brief.");
    }

    [Fact]
    public async Task GetAsync_HebrewInstanceSuffix_IsDroppedForPlaceLookup()
    {
        GivenWord(1, 1, "Babel");
        GivenHebrew(1, new HebrewReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "בָּבֶל", Strongs = "H0894_A", MappingCreatedAt = Created });
        _words.GetNamedEntityAsync("H0894", Arg.Any<CancellationToken>())
            .Returns(new NamedEntityRow { Kind = "place", Name = "Babel", Brief = "Sample brief." });

        var entity = (await _sut.GetAsync(1))!.Readings.Single().Entity;

        entity!.Kind.ShouldBe("place");
    }

    private static readonly GeoPlace SecurePlace = new("a000001", "Nineveh", "nineveh", "settlement", GeoCertainties.Secure, "Mosul", 43.15, 36.36,
        GeoPointKinds.Point, null);

    private void GivenNamedWord(string kind, params GeoPlace[] places)
    {
        GivenWord(1, 32, "Ninive");
        GivenHebrew(1, new HebrewReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "נִינְוֵה", Strongs = "H5210", MappingCreatedAt = Created });
        _words.GetNamedEntityAsync("H5210", Arg.Any<CancellationToken>())
            .Returns(new NamedEntityRow { Kind = kind, Name = "Nineveh", Brief = "Sample brief.", Strongs = "H5210G" });
        // The word's verse and the lexicon's number, not the number of the reading.
        _places.GetPlacesOfVerseAsync("H5210G", 32001001, Arg.Any<CancellationToken>()).Returns(places);
    }

    [Fact]
    public async Task GetAsync_SecurePlace_HasPointAndSourceWithoutCandidates()
    {
        GivenNamedWord("place", SecurePlace);

        var location = (await _sut.GetAsync(1))!.Readings.Single().Entity!.Location;

        location.ShouldNotBeNull();
        location.Certainty.ShouldBe("secure");
        location.ModernName.ShouldBe("Mosul");
        location.Longitude.ShouldBe(43.15);
        location.Latitude.ShouldBe(36.36);
        location.PointKind.ShouldBe("point");
        location.Candidates.ShouldBeEmpty();
        location.SourceUrl.ShouldBe("https://www.openbible.info/geo/ancient/a000001/nineveh");
        await _places.DidNotReceiveWithAnyArgs().GetCandidatesAsync(default!, default);
    }

    [Fact]
    public async Task GetAsync_DisputedPlace_HasCandidatesWithoutPoint()
    {
        GivenNamedWord("place", new GeoPlace("a000002", "Ai", "ai-1", null, GeoCertainties.Disputed, null, null, null, null, null));
        _places.GetCandidatesAsync("a000002", Arg.Any<CancellationToken>())
            .Returns([new GeoPlaceCandidate("a000002", 2, "Second", 300), new GeoPlaceCandidate("a000002", 1, "First", 400)]);

        var location = (await _sut.GetAsync(1))!.Readings.Single().Entity!.Location!;

        location.Longitude.ShouldBeNull();
        location.Candidates.Select(c => (c.ModernName, c.Score)).ShouldBe([("First", 400), ("Second", 300)]);
    }

    [Fact]
    public async Task GetAsync_PlaceWithoutMatch_HasNoLocation()
    {
        GivenNamedWord("place");

        (await _sut.GetAsync(1))!.Readings.Single().Entity!.Location.ShouldBeNull();
    }

    [Fact]
    public async Task GetAsync_TwoDatasetPlacesInTheVerse_HasNoLocation()
    {
        GivenNamedWord("place", SecurePlace, SecurePlace with { Id = "a000003" });

        (await _sut.GetAsync(1))!.Readings.Single().Entity!.Location.ShouldBeNull();
    }

    [Fact]
    public async Task GetAsync_Person_HasNoLocation()
    {
        GivenNamedWord("person", SecurePlace);

        (await _sut.GetAsync(1))!.Readings.Single().Entity!.Location.ShouldBeNull();
        await _places.DidNotReceiveWithAnyArgs().GetPlacesOfVerseAsync(default!, default, default);
    }

    [Fact]
    public async Task GetAsync_NoEntity_OmitsEntity()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());

        (await _sut.GetAsync(26001))!.Readings.Single().Entity.ShouldBeNull();
    }

    [Fact]
    public async Task GetAsync_NtVerseWithApparatus_AddsTextVariantsHint()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());
        _words.HasTextVariantsAsync(43001001, Arg.Any<CancellationToken>()).Returns(true);

        (await _sut.GetAsync(26001))!.Hints.ShouldBe(["textVariants"]);
    }

    [Fact]
    public async Task GetAsync_OtWord_NeverQueriesApparatus()
    {
        GivenWord(1, 1, "Anfang");
        GivenHebrew(1, new HebrewReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "רֵאשִׁית", Strongs = "H7225G", MappingCreatedAt = Created });
        _words.HasTextVariantsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(true);

        (await _sut.GetAsync(1))!.Hints.ShouldBeNull();
        await _words.DidNotReceive().HasTextVariantsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_VerseWithoutTsk_OmitsCrossReferences()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());

        var result = (await _sut.GetAsync(26001))!;

        result.CrossReferences.ShouldBeNull();
        result.CrossReferencesTruncated.ShouldBeNull();
    }

    [Fact]
    public async Task GetAsync_TskTargets_MapsSingleVersesAndRanges()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());
        _tsk.GetOutgoingAsync(43001001, 43001001, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
        [
            new TskCrossReference { SourceHebRefId = 43001001, Scope = "Word", TargetStartHebRefId = 1001001 },
            new TskCrossReference { SourceHebRefId = 43001001, Scope = "Word", TargetStartHebRefId = 20008022, TargetEndHebRefId = 20008024 },
            new TskCrossReference { SourceHebRefId = 43001001, Scope = "Word", TargetStartHebRefId = 58009021, TargetEndHebRefId = 58009015 },
            new TskCrossReference { SourceHebRefId = 43001001, Scope = "Word", TargetStartHebRefId = 19023001, TargetEndHebRefId = 19023001 },
            new TskCrossReference { SourceHebRefId = 43001001, Scope = "Word", TargetStartHebRefId = 19023006, TargetEndHebRefId = 19024002 },
        ]);

        var result = (await _sut.GetAsync(26001))!;

        result.CrossReferences!.Select(r => (r.BibleBookId, r.Chapter, r.Verse, r.EndVerse)).ShouldBe(
        [
            (1, 1, 1, (int?)null),
            (20, 8, 22, 24),
            (58, 9, 15, 21),
            (19, 23, 1, null),
            (19, 23, 6, null),
        ]);
        result.CrossReferencesTruncated.ShouldBeNull();
    }

    [Fact]
    public async Task GetAsync_MoreThanTwentyTskTargets_ListsTwentyAndFlagsTruncation()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());
        _tsk.GetOutgoingAsync(43001001, 43001001, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
            Enumerable.Range(1, 21).Select(i => new TskCrossReference { SourceHebRefId = 43001001, Scope = "x", TargetStartHebRefId = 1001000 + i }).ToList());

        var result = (await _sut.GetAsync(26001))!;

        result.CrossReferences!.Count.ShouldBe(20);
        result.CrossReferences[0].Verse.ShouldBe(1);
        result.CrossReferencesTruncated.ShouldBe(true);
    }

    [Fact]
    public async Task GetAsync_CuratedTsk_HighlightedBeyondTwentyMovesFirst_HiddenDropped()
    {
        GivenWord(26001, 43, "Wort");
        GivenGreek(26001, Logos());
        var rows = Enumerable.Range(1, 21).Select(i => new TskCrossReference { SourceHebRefId = 43001001, Scope = "x", TargetStartHebRefId = 1001000 + i }).ToList();
        rows[0] = new TskCrossReference { SourceHebRefId = 43001001, Scope = "x", TargetStartHebRefId = 1001001, Rating = "hide" };
        rows.Add(new TskCrossReference { SourceHebRefId = 43001001, Scope = "x", TargetStartHebRefId = 19033006, Rating = "highlight", Comment = "Schöpfung durch das Wort" });
        _tsk.GetOutgoingAsync(43001001, 43001001, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(rows);

        var result = (await _sut.GetAsync(26001, TestContext.Current.CancellationToken))!;

        result.CrossReferences!.Count.ShouldBe(20);
        (result.CrossReferences[0].BibleBookId, result.CrossReferences[0].Rating, result.CrossReferences[0].Comment).ShouldBe((19, "highlight", "Schöpfung durch das Wort"));
        result.CrossReferences.ShouldNotContain(r => r.BibleBookId == 1 && r.Verse == 1);
        result.CrossReferencesTruncated.ShouldBe(true);
    }

    [Fact]
    public async Task GetAsync_WordWithoutMapping_StillGetsVerseCrossReferences()
    {
        GivenWord(26001, 43, "Es");
        GivenGreek(26001);
        _tsk.GetOutgoingAsync(43001001, 43001001, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
            [new TskCrossReference { SourceHebRefId = 43001001, Scope = "x", TargetStartHebRefId = 1001001 }]);

        (await _sut.GetAsync(26001))!.CrossReferences!.Count.ShouldBe(1);
    }

    [Fact]
    public async Task GetAsync_GermanWordPart_IsOmittedWhenWholeWordOrStar()
    {
        GivenWord(1, 43, "Wort");
        GivenGreek(1,
            new GreekReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "α", Strongs = "G1", GermanWordPart = "wort", MappingCreatedAt = Created },
            new GreekReadingRow { StepWordId = 2, PositionInVerse = 2, Original = "β", Strongs = "G2", GermanWordPart = "Wo", MappingCreatedAt = Created });

        var readings = (await _sut.GetAsync(1))!.Readings;

        readings[0].GermanWordPart.ShouldBeNull();
        readings[1].GermanWordPart.ShouldBe("Wo");
    }

    [Fact]
    public async Task GetAsync_OtWord_BuildsHebrewReadingWithMorphemes()
    {
        GivenWord(500, 1, "Im");
        GivenHebrew(500, new HebrewReadingRow
        {
            StepWordId = 77, PositionInVerse = 1, Original = "בְּרֵאשִׁית", Transliteration = "bere'shit",
            Strongs = "H7225G", DisambiguatedStrongs = "H9003/{H7225G}", ContextGloss = "in beginning",
            MorphologyCode = "HR/Ncfsa", MappingCreatedAt = Created
        });
        _morphemes.GetByStepWordIdsAsync(Arg.Any<int[]>(), Arg.Any<CancellationToken>()).Returns([
            new HebrewMorpheme { StepHebrewWordsId = 77, PositionInWord = 2, IsRoot = true, Hebrew = "רֵאשִׁית", StrongsNumber = "H7225G" },
            new HebrewMorpheme { StepHebrewWordsId = 77, PositionInWord = 1, IsRoot = false, Hebrew = "בְּ", StrongsNumber = "H9003" },
        ]);
        _lexicon.GetEntriesAsync(Arg.Is<StrongsNumber>(s => s.Number == 7225 && s.Extra == "G"), Arg.Any<CancellationToken>()).Returns([
            new LexiconEntry { Extra = "F", Number = 7225, OriginalWord = "wrong", Transliteration = "t", Gloss = "g" },
            new LexiconEntry { Extra = "G", Number = 7225, OriginalWord = "רֵאשִׁית", Transliteration = "re'shit", Gloss = "beginning" },
        ]);

        var reading = (await _sut.GetAsync(500))!.Readings.Single();

        reading.Language.ShouldBe("hebrew");
        reading.Strongs.ShouldBe("H7225G");
        reading.Lemma.ShouldBe("רֵאשִׁית");
        reading.Gloss.ShouldBe("beginning");
        reading.ContextGloss.ShouldBe("in beginning");
        reading.Morphology!.PartOfSpeech.ShouldBe("noun");
        reading.Morphology.Code.ShouldBe("HR/Ncfsa");
        reading.Lexicon!.Lemma.ShouldBe("רֵאשִׁית");
        reading.Morphemes!.Select(m => m.Role).ShouldBe(["prefix", "root"]);
        reading.Morphemes[0].Morphology!.PartOfSpeech.ShouldBe("preposition");
        reading.Morphemes[1].Morphology!.PartOfSpeech.ShouldBe("noun");
    }

    [Fact]
    public async Task GetAsync_AramaicCode_IsAramaic()
    {
        GivenWord(500, 27, "König");
        GivenHebrew(500, new HebrewReadingRow
        {
            StepWordId = 1, PositionInVerse = 1, Original = "מֶלֶךְ", Strongs = "H4430", MorphologyCode = "ANcmsd", MappingCreatedAt = Created
        });

        (await _sut.GetAsync(500))!.Readings.Single().Language.ShouldBe("aramaic");
    }

    [Fact]
    public async Task GetAsync_StrongsThatFailsToParse_GivesReadingWithoutLexicon()
    {
        GivenWord(1, 43, "x");
        GivenGreek(1, new GreekReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "α", Strongs = "not-a-number", MappingCreatedAt = Created });

        var reading = (await _sut.GetAsync(1))!.Readings.Single();

        reading.Lexicon.ShouldBeNull();
        await _lexicon.DidNotReceive().GetEntriesAsync(Arg.Any<StrongsNumber>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_LexiconWithoutExtra_PrefersEntryWithoutExtra()
    {
        GivenWord(1, 43, "x");
        GivenGreek(1, new GreekReadingRow { StepWordId = 1, PositionInVerse = 1, Original = "α", Strongs = "G26", MappingCreatedAt = Created });
        _lexicon.GetEntriesAsync(Arg.Any<StrongsNumber>(), Arg.Any<CancellationToken>()).Returns([
            new LexiconEntry { Extra = "A", OriginalWord = "with-extra", Transliteration = "", Gloss = "" },
            new LexiconEntry { Extra = null, OriginalWord = "plain", Transliteration = "", Gloss = "" },
        ]);

        (await _sut.GetAsync(1))!.Readings.Single().Lexicon!.Lemma.ShouldBe("plain");
    }

    [Fact]
    public async Task GetAsync_AddedWord_HasNoReadingsAndLinksItsParent()
    {
        GivenWord(7, 43, "das", position: 4);
        GivenGreek(7, new GreekReadingRow { IsAddedWord = true, StepWordId = null, MappingCreatedAt = Created });
        _words.GetCoMappedWordsAsync(7, false, Arg.Any<CancellationToken>()).Returns([
            new CoMappedWordRow { WordId = 8, WordInContext = "Wort", PositionInVerse = 5, Relation = "parent" }
        ]);

        var detail = await _sut.GetAsync(7);

        detail!.IsAddedWord.ShouldBe(true);
        detail.Readings.ShouldBeEmpty();
        detail.Mapping.ShouldNotBeNull();
        detail.CoMappedWords!.ShouldHaveSingleItem().Relation.ShouldBe("parent");
    }

    [Fact]
    public async Task GetAsync_NoMappingRows_HasNoMappingNoCoMappedAndNoHints()
    {
        GivenWord(1, 43, "x");
        GivenGreek(1);

        var detail = await _sut.GetAsync(1);

        detail!.Readings.ShouldBeEmpty();
        detail.Mapping.ShouldBeNull();
        detail.CoMappedWords.ShouldBeNull();
        detail.Hints.ShouldBeNull();
        detail.IsAddedWord.ShouldBeNull();
        await _words.DidNotReceive().GetCoMappedWordsAsync(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_SharedOriginal_FillsCoMappedWordsAndSharedWithWordIds()
    {
        GivenWord(2, 1, "Erde", position: 4);
        GivenHebrew(2, new HebrewReadingRow { StepWordId = 90, PositionInVerse = 4, Original = "וְהָאָרֶץ", Strongs = "H776", MorphologyCode = "HC/Td/Ncbsa", MappingCreatedAt = Created });
        _words.GetCoMappedWordsAsync(2, true, Arg.Any<CancellationToken>()).Returns([
            new CoMappedWordRow { WordId = 3, WordInContext = "die", PositionInVerse = 3, Relation = "sameOriginal", StepWordId = 90 },
            new CoMappedWordRow { WordId = 1, WordInContext = "Und", PositionInVerse = 2, Relation = "sameOriginal", StepWordId = 90 },
            new CoMappedWordRow { WordId = 1, WordInContext = "Und", PositionInVerse = 2, Relation = "addedWord" },
        ]);

        var detail = await _sut.GetAsync(2);

        detail!.CoMappedWords!.Select(c => (c.WordId, c.Relation)).ShouldBe([(1, "addedWord"), (3, "sameOriginal")]);
        detail.Readings.Single().SharedWithWordIds.ShouldBe([1, 3]);
    }
}
