using UnshackledWord.Application.Features.Lxx;

namespace UnshackledWord.Application.Tests.Features.Lxx;

public class LxxEquivalentMatcherTests
{
    private const int Gen11 = 1001001;

    [Fact]
    public void Matches_Gen_1_1_although_macula_writes_chi_as_xi()
    {
        var result = Single("ἀρξῇ", Words(Gen11, "ΕΝ", "ἀρχῇ", "ἐποίησεν"));

        result.Outcome.ShouldBe(LxxEquivalentOutcome.Word);
        result.LxxWordId.ShouldBe(2);
        result.Form.ShouldBe("ἀρχῇ");
    }

    [Fact]
    public void Returns_swetes_spelling_without_punctuation_and_keeps_the_elision_mark()
    {
        Single("ἀβύσσου", Words(Gen11, "ἀβύσσου·")).Form.ShouldBe("ἀβύσσου");
        Single("κατ’", Words(Gen11, "κατ᾽", "εἰκόνα")).Form.ShouldBe("κατ᾽");
    }

    [Fact]
    public void Gives_a_form_occurring_twice_the_level_form_without_a_position()
    {
        var results = Match([Cell("a", Gen11, "γῆν"), Cell("b", Gen11, "γῆν")], Words(Gen11, "γῆν.", "καὶ", "γῆν"));

        results.ShouldAllBe(r => r.Outcome == LxxEquivalentOutcome.Form && r.Form == "γῆν" && r.LxxWordId == null);
    }

    [Fact]
    public void Gives_level_form_when_swete_has_the_form_more_often_and_only_the_accent_differs()
    {
        var result = Single("καὶ", Words(Gen11, "Καὶ", "καὶ"));

        result.Outcome.ShouldBe(LxxEquivalentOutcome.Form);
        result.Form.ShouldBe("καί");
    }

    [Fact]
    public void Drops_a_form_occurring_less_often_in_swete_than_in_macula()
    {
        var results = Match([Cell("a", Gen11, "γῆν"), Cell("b", Gen11, "γῆν")], Words(Gen11, "γῆν"));

        results.ShouldAllBe(r => r.Outcome == LxxEquivalentOutcome.Missing && r.Form == null);
    }

    [Fact]
    public void Drops_words_that_share_a_key_only_because_of_xi_and_chi()
    {
        var result = Single("ἔχω", Words(Gen11, "ἔχω", "ἔξω"));

        result.Outcome.ShouldBe(LxxEquivalentOutcome.Ambiguous);
        result.Form.ShouldBeNull();
    }

    [Theory]
    [InlineData("{δ}")]
    [InlineData("’’")]
    [InlineData("ἐν|ἐμοί")]
    [InlineData("^^^")]
    [InlineData("")]
    public void Ignores_cells_that_are_not_one_greek_word(string cell)
    {
        var result = Single(cell, Words(Gen11, "δ", "ἐν", "ἐμοί"));

        result.Outcome.ShouldBe(LxxEquivalentOutcome.NoCell);
    }

    [Fact]
    public void Ignored_cells_do_not_count_against_a_word()
    {
        var results = Match([Cell("a", Gen11, "ἐν"), Cell("b", Gen11, "ἐν|ἐμοί")], Words(Gen11, "ἐν"));

        results.Single(r => r.TokenId == "a").Outcome.ShouldBe(LxxEquivalentOutcome.Word);
    }

    [Fact]
    public void Counts_each_verse_on_its_own()
    {
        var results = Match([Cell("a", Gen11, "γῆν"), Cell("b", 1001002, "γῆν")], [Word(1, Gen11, "γῆν"), Word(2, 1001002, "γῆν")]);

        results.Single(r => r.TokenId == "a").LxxWordId.ShouldBe(1);
        results.Single(r => r.TokenId == "b").LxxWordId.ShouldBe(2);
    }

    [Fact]
    public void Uses_the_old_greek_in_daniel_3()
    {
        const int dan31 = 27003001;
        var result = Single("εἰκόνα", [Word(1, dan31, "εἰκόνα", "th"), Word(2, dan31, "εἰκόνα", "og")], dan31);

        result.Outcome.ShouldBe(LxxEquivalentOutcome.Word);
        result.LxxWordId.ShouldBe(2);
    }

    [Fact]
    public void Finds_no_verse_for_a_daniel_word_that_only_theodotion_has()
    {
        const int dan31 = 27003001;

        Single("εἰκόνα", [Word(1, dan31, "εἰκόνα", "th")], dan31).Outcome.ShouldBe(LxxEquivalentOutcome.NoVerse);
    }

    [Fact]
    public void Matches_psalm_10_1_in_the_swete_verse_numbered_9_22()
    {
        // Swete's Psalm 9:22 carries the key of STEP's Psalm 10:1; the matcher goes by the key only.
        const int ps101 = 19010001;
        const int ps922 = 19009022;
        var words = new[] { Word(1, ps922, "κύριε"), Word(2, ps101, "Ἵνα"), Word(3, ps101, "τί,"), Word(4, ps101, "κύριε,") };

        var result = Single("κύριε", words, ps101);

        result.Outcome.ShouldBe(LxxEquivalentOutcome.Word);
        result.LxxWordId.ShouldBe(4);
    }

    [Fact]
    public void Finds_no_verse_for_a_token_without_an_aligned_step_word()
        => Match([Cell("a", null, "γῆν")], Words(Gen11, "γῆν")).Single().Outcome.ShouldBe(LxxEquivalentOutcome.NoVerse);

    [Theory]
    [InlineData("τὴν")]
    [InlineData("τῷ")]
    [InlineData("ὁ")]
    [InlineData("αἱ")]
    public void Accepts_a_greek_article_only_for_the_hebrew_article(string article)
    {
        var words = Words(Gen11, article, "γῆ");

        Match([Cell("a", Gen11, article, isArticle: true)], words).Single().Outcome.ShouldBe(LxxEquivalentOutcome.Word);
        var foreign = Match([Cell("a", Gen11, article)], words).Single();
        foreign.Outcome.ShouldBe(LxxEquivalentOutcome.Article);
        foreign.Form.ShouldBeNull();
        foreign.LxxWordId.ShouldBeNull();
    }

    [Fact]
    public void Drops_a_foreign_article_at_level_form_too_and_still_counts_it()
    {
        var words = Words(Gen11, "τῆς", "γῆς", "τῆς");

        var results = Match([Cell("prep", Gen11, "τῆς"), Cell("art", Gen11, "τῆς", isArticle: true)], words);

        results.Single(r => r.TokenId == "prep").Outcome.ShouldBe(LxxEquivalentOutcome.Article);
        results.Single(r => r.TokenId == "art").Outcome.ShouldBe(LxxEquivalentOutcome.Form);
    }

    [Theory]
    [InlineData("ὁ", true)]
    [InlineData("Ὁ", true)]
    [InlineData("ἡ", true)]
    [InlineData("οἱ", true)]
    [InlineData("αἱ,", true)]
    [InlineData("τὸν", true)]
    [InlineData("τόν", true)]
    [InlineData("ΤΟΥΣ", true)]
    [InlineData("ὃ", false)]
    [InlineData("ὅ", false)]
    [InlineData("ἣ", false)]
    [InlineData("οἳ", false)]
    [InlineData("αἵ", false)]
    [InlineData("ὃς", false)]
    [InlineData("ᾗ", false)]
    [InlineData("ἢ", false)]
    [InlineData("ἦ", false)]
    [InlineData("τίς", false)]
    [InlineData("αὐτῆς", false)]
    public void Tells_the_greek_article_from_the_relative_and_other_short_words(string greek, bool expected)
        => LxxEquivalentMatcher.IsGreekArticle(greek).ShouldBe(expected);

    [Fact]
    public void Keeps_a_relative_pronoun_for_the_hebrew_relative()
        => Single("ὃ", Words(Gen11, "ὃ")).Outcome.ShouldBe(LxxEquivalentOutcome.Word);

    [Theory]
    [InlineData("746", "G0746")]
    [InlineData("4675", "G4771")]
    [InlineData("2071", "G1510")]
    [InlineData("3450", "G3165")]
    [InlineData("9999", null)]
    [InlineData("", null)]
    [InlineData("1722|1698", null)]
    public void Resolves_strongs_numbers_to_step_form(string source, string? expected)
        => LxxStrongsFormNumbers.Resolve(source, new HashSet<int> { 746, 4675 }).ShouldBe(expected);

    [Fact]
    public void Form_table_never_maps_onto_another_form_of_the_table()
        => LxxStrongsFormNumbers.Lemmas.Values.ShouldAllBe(lemma => !LxxStrongsFormNumbers.Lemmas.ContainsKey(lemma));

    private static LxxEquivalentResult Single(string cell, IReadOnlyList<LxxEquivalentWord> words, int refId = Gen11)
        => Match([Cell("a", refId, cell)], words).Single();

    private static IReadOnlyList<LxxEquivalentResult> Match(IReadOnlyList<LxxEquivalentCell> cells, IReadOnlyList<LxxEquivalentWord> words)
        => LxxEquivalentMatcher.Match(cells, words);

    private static LxxEquivalentCell Cell(string id, int? refId, string greek, bool isArticle = false) => new(id, refId, greek, isArticle);

    private static LxxEquivalentWord Word(int id, int refId, string greek, string textForm = "") => new(id, refId, textForm, greek);

    private static IReadOnlyList<LxxEquivalentWord> Words(int refId, params string[] greek) => greek.Select((g, i) => Word(i + 1, refId, g)).ToList();
}
