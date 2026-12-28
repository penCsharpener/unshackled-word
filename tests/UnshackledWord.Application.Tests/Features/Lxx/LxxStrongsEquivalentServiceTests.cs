using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Tests.Features.Lxx;

/// <summary>Roadmap 0043.6: one result per Hebrew word, both directions with the same rule.</summary>
public class LxxStrongsEquivalentServiceTests
{
    private readonly ILxxEquivalentReadRepository _equivalents = Substitute.For<ILxxEquivalentReadRepository>();
    private readonly IStrongsLexiconRepository _lexicon = Substitute.For<IStrongsLexiconRepository>();

    public LxxStrongsEquivalentServiceTests()
    {
        _lexicon.GetEntriesAsync(Arg.Any<StrongsNumber>(), Arg.Any<CancellationToken>()).Returns([]);
        _equivalents.GetLexiconAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    private static LxxMainWordTokenRow Token(int id, string? strongs, bool form = true, bool content = true, int? lxxWordId = null, string? tag = null, bool taken = false, int verse = 1,
        string root = "H2617A") => new()
    {
        StepWordId = id, LxxRefId = verse, HebrewStrongs = root, IsContent = content, HasForm = form, Strongs = strongs, LxxWordId = lxxWordId, ConfirmedStrongs = tag,
        LxxWordHasConfirmedLink = taken,
    };

    private static LxxMainWordLinkRow Link(int id, int lxxWordId, string? strongs, string? morphology, string textForm = "") =>
        new() { StepWordId = id, LxxWordId = lxxWordId, ConfirmedStrongs = strongs, Morphology = morphology, TextForm = textForm };

    private static LxxMainWord Single(LxxMainWordTokenRow token, params LxxMainWordLinkRow[] links) =>
        LxxEquivalentResolver.ResolveMainWords(new LxxMainWordRows([token], links)).ShouldHaveSingleItem();

    private LxxStrongsEquivalentService Service() => new(_equivalents, _lexicon);

    [Fact]
    public async Task Hebrew_counts_add_up_to_the_occurrences()
    {
        _equivalents.GetMainWordsOfHebrewAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new LxxMainWordRows(
        [
            Token(1, "G1656"), Token(2, "G1656"), Token(3, "G1343", verse: 2), Token(4, null), Token(5, null, form: false), Token(6, null, form: false, content: false),
            // two content morphemes in one word count once
            Token(7, null, form: false), Token(7, "G1656", verse: 1),
        ], []));

        var result = (await Service().GetAsync("h2617", TestContext.Current.CancellationToken))!;

        result.Items.Select(i => (i.Strongs, i.Count, i.VerseCount)).ShouldBe([("G1656", 3, 1), ("G1343", 1, 1)]);
        (result.Language, result.OccurrenceCount, result.WithoutStrongs, result.WithoutResult).ShouldBe(("hebrew", 7, 1, 2));
    }

    [Fact]
    public async Task A_function_word_gets_no_list_in_either_direction()
    {
        _equivalents.GetMainWordsOfHebrewAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(new LxxMainWordRows([Token(1, "G1909"), Token(2, null, false, false), Token(3, null, false, false)], []));
        _equivalents.GetContentShareAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new LxxContentShareRow { Total = 10, Content = 4 });

        var hebrew = (await Service().GetAsync("H5921A", TestContext.Current.CancellationToken))!;
        var greek = (await Service().GetAsync("G1722", TestContext.Current.CancellationToken))!;

        hebrew.Items.ShouldBeEmpty();
        hebrew.OccurrenceCount.ShouldBeNull();
        greek.Items.ShouldBeEmpty();
        await _equivalents.DidNotReceive().GetMainWordsOfGreekAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Greek_ignores_the_variant_letter_and_words_whose_confirmed_tag_has_another_number()
    {
        _equivalents.GetContentShareAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new LxxContentShareRow { Total = 3, Content = 3 });
        _equivalents.GetMainWordsOfGreekAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new LxxMainWordRows(
            [Token(1, "G1093", root: "H0776G"), Token(2, "G1093", tag: "G1093H", root: "H0776G"), Token(3, "G1093", tag: "G5561", root: "H0127"), Token(4, "G1093", root: "H0127")], []));
        _equivalents.GetLexiconAsync(Arg.Any<IReadOnlyCollection<int>>(), true, Arg.Any<CancellationToken>()).Returns(
            [new LexiconEntry { Number = 776, Extra = "G", OriginalWord = "אֶ֫רֶץ", Transliteration = "e.rets", Gloss = "land: country", Morphology = "" }]);

        var result = (await Service().GetAsync("G1093G", TestContext.Current.CancellationToken))!;

        result.Strongs.ShouldBe("G1093");
        result.Items.Select(i => (i.Strongs, i.Gloss, i.Count)).ShouldBe([("H0776G", "land: country", 2), ("H0127", null, 1)]);
        result.OccurrenceCount.ShouldBeNull();
        result.WithoutResult.ShouldBeNull();
    }

    [Fact]
    public async Task A_number_without_its_own_lexicon_entry_takes_what_its_variants_have_in_common()
    {
        _equivalents.GetMainWordsOfHebrewAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new LxxMainWordRows([Token(1, "G2962")], []));
        _equivalents.GetLexiconAsync(Arg.Any<IReadOnlyCollection<int>>(), false, Arg.Any<CancellationToken>()).Returns(
        [
            new LexiconEntry { Number = 2962, Extra = "G", OriginalWord = "κύριος", Transliteration = "kurios", Gloss = "lord: God", Morphology = "" },
            new LexiconEntry { Number = 2962, Extra = "H", OriginalWord = "κύριος", Transliteration = "kurios", Gloss = "lord: master", Morphology = "" },
        ]);

        var item = (await Service().GetAsync("H3068", TestContext.Current.CancellationToken))!.Items.ShouldHaveSingleItem();

        (item.Strongs, item.Lemma, item.Gloss).ShouldBe(("G2962", "κύριος", "lord"));
    }

    [Fact]
    public async Task Something_else_than_a_number_gives_nothing() =>
        (await Service().GetAsync("abc", TestContext.Current.CancellationToken)).ShouldBeNull();

    [Fact]
    public void A_macula_word_with_a_confirmed_link_elsewhere_is_not_used() =>
        Single(Token(1, "G0746", lxxWordId: 2, taken: true)).Result.ShouldBe(LxxMainWordResult.Nothing);

    [Fact]
    public void Confirmed_links_count_their_content_word_only()
    {
        Single(Token(1, "G9999", lxxWordId: 5), Link(1, 1, "G1722", "PREP"), Link(1, 2, "G0746", "N-DSF")).Strongs.ShouldBe("G0746");
        Single(Token(1, "G9999"), Link(1, 1, "G3588", "T-GSF")).Result.ShouldBe(LxxMainWordResult.Nothing);
        Single(Token(1, "G9999"), Link(1, 1, null, null)).Result.ShouldBe(LxxMainWordResult.NoNumber);
    }

    [Fact]
    public void Several_confirmed_content_words_need_maculas_position()
    {
        LxxMainWordLinkRow[] links = [Link(1, 1, "G2222", "N-NSF"), Link(1, 2, "G0746", "N-DSF")];

        Single(Token(1, "G0746", lxxWordId: 2, taken: true), links).Strongs.ShouldBe("G0746");
        Single(Token(1, "G0746"), links).Result.ShouldBe(LxxMainWordResult.Nothing);
    }

    [Fact]
    public void Confirmed_links_in_daniel_prefer_the_old_greek() =>
        Single(Token(1, null, form: false), Link(1, 1, "G2222", "N-NSF", "th"), Link(1, 2, "G0746", "N-DSF", "og")).Strongs.ShouldBe("G0746");
}
