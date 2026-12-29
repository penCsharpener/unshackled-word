using UnshackledWord.Application.Features.GrammarForms;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class LemmaSearchTests
{
    private static LemmaGroupInfo Group(string strongs, string lemma, string translit, string gloss, int count, string? de = null, string[]? variants = null) =>
        new(1, "grc", $"{strongs} {lemma}", strongs, lemma, lemma, translit, gloss, de, "verb", variants ?? [strongs], count, 0, 0, 0);

    private static readonly LemmaGroupInfo Luo = Group("G3089", "λύω", "luō", "to loose", 44, "lösen");
    private static readonly LemmaGroupInfo Luomai = Group("G3090", "λύμαι", "luomai", "to dissolve", 90);
    private static readonly LemmaGroupInfo Logos = Group("G3056", "λόγος", "logos", "word", 330, "Wort");
    private static readonly LemmaGroupInfo[] All = [Luomai, Logos, Luo, Group("G0026", "ἀγάπη", "agapē", "love", 116, "Liebe"), Group("G2600", "κατά", "kata", "down", 5)];

    [Theory]
    [InlineData("G3089", 'G', "3089", "")]
    [InlineData("g3089", 'G', "3089", "")]
    [InlineData("H6965", 'H', "6965", "")]
    [InlineData("h6965b", 'H', "6965", "B")]
    [InlineData("G30", 'G', "30", "")]
    public void Parse_DetectsStrongsTokens(string q, char letter, string digits, string suffix)
    {
        var query = LemmaSearchQuery.Parse(q);

        query.Strongs.ShouldBe([new StrongsToken(letter, digits, suffix)]);
        query.Words.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_MixedTokens_SplitsStrongsAndFoldedWords()
    {
        var query = LemmaSearchQuery.Parse("λύω G3089");

        query.Strongs.Count.ShouldBe(1);
        query.Words.ShouldBe(["λυω"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Parse_Blank_IsEmpty(string? q) => LemmaSearchQuery.Parse(q).IsEmpty.ShouldBeTrue();

    [Theory]
    [InlineData("luo")]
    [InlineData("λυω")]
    [InlineData("λύω")]
    [InlineData("G3089")]
    [InlineData("λύω G3089")]
    [InlineData("lösen")]
    public void Rank_ListsLuoFirst(string q)
    {
        var hits = LemmaSearch.Rank(All, LemmaSearchQuery.Parse(q), 20);

        hits[0].ShouldBe(Luo);
    }

    [Fact]
    public void Rank_LuoPrefix_ComesAfterTheExactMatchEvenWhenMoreFrequent()
    {
        var hits = LemmaSearch.Rank(All, LemmaSearchQuery.Parse("luo"), 20);

        hits.ShouldBe([Luo, Luomai]);
    }

    [Fact]
    public void Rank_StrongsPrefix_ListsTheHundred()
    {
        var hits = LemmaSearch.Rank(All, LemmaSearchQuery.Parse("G30"), 20);

        hits.Select(h => h.BaseStrongs).ShouldBe(["G3056", "G3090", "G3089"]);
    }

    [Fact]
    public void Rank_ShortNumber_IsAPrefixOfTheFourDigitKey_PaddedNumberIsExact()
    {
        LemmaSearch.Rank(All, LemmaSearchQuery.Parse("G26"), 20).Select(h => h.BaseStrongs).ShouldBe(["G2600"]);
        LemmaSearch.Rank(All, LemmaSearchQuery.Parse("G0026"), 20).Select(h => h.BaseStrongs).ShouldBe(["G0026"]);
    }

    [Fact]
    public void Rank_VariantSuffix_MatchesVariantsOnly()
    {
        var group = Group("H6965", "קוּם", "qum", "to arise", 10, variants: ["H6965A", "H6965B"]);

        LemmaSearch.Rank([group], LemmaSearchQuery.Parse("H6965B"), 20).ShouldBe([group]);
        LemmaSearch.Rank([group], LemmaSearchQuery.Parse("H6965C"), 20).ShouldBeEmpty();
    }

    [Fact]
    public void Rank_AllTokensMustMatch() => LemmaSearch.Rank(All, LemmaSearchQuery.Parse("λυω G3056"), 20).ShouldBeEmpty();

    [Fact]
    public void Rank_Take_IsClamped() => LemmaSearch.Rank(All, LemmaSearchQuery.Parse("G"), 0).ShouldBeEmpty();

    private static readonly LemmaGroupInfo Semeion = Group("G4592", "σημεῖον", "sēmeion", "sign", 77);
    private static readonly LemmaGroupInfo Oth = Group("H0226", "אוֹת", "ot", "sign", 80);
    private static readonly LemmaGroupInfo Ho = Group("G3588", "ὁ", "ho", "the", 20000);

    private static readonly LemmaRenderingInfo[] Renderings =
    [
        new("G4592", "zeichen", "NOUN", 77),
        new("H0226", "zeichen", "NOUN", 29),
        new("H0226", "der zeichen", "DET NOUN", 20),
        new("H0226", "wunderzeichen", "NOUN", 2),
        new("G3588", "der", "DET", 19000),
        new("G3588", "zeichen", "NOUN", 100),
    ];

    private static IReadOnlyList<LemmaGroupInfo> Find(string q) =>
        LemmaSearch.Rank(LemmaSearch.Prepare([Ho, Oth, Semeion], Renderings), LemmaSearchQuery.Parse(q), 20);

    [Theory]
    [InlineData("Zeichen")]
    [InlineData("zeich")]
    public void Rank_GermanRendering_MostOftenRenderedFirst_WithoutRareRenderings(string q) => Find(q).ShouldBe([Semeion, Oth]);

    [Fact]
    public void Rank_WordsOfAPhraseThatAreNoContentWords_AreNotSearchable() => Find("der").ShouldBe([Ho]);

    [Fact]
    public void Rank_StartOfAnotherRendering_ComesAfterTheWholeWord()
    {
        LemmaGroupInfo wonder = Group("G5059", "τέρας", "teras", "wonders", 16), wonderful = Group("G2298", "θαυμάσιος", "thaumasios", "marvelous", 90);
        var entries = LemmaSearch.Prepare([wonderful, wonder], [new("G5059", "wunder", "NOUN", 16), new("G2298", "wunderbar", "ADJ", 90)]);

        LemmaSearch.Rank(entries, LemmaSearchQuery.Parse("Wunder"), 20).ShouldBe([wonder, wonderful]);
    }
}
