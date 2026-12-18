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
}
