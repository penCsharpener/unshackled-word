using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Seed.Anchoring;

namespace UnshackledWord.Application.Tests.Features.ColorLayers;

/// <summary>Roadmap 0044.8: what a rule hits.</summary>
public class ColorRuleMatcherTests
{
    private static ColorRuleDefinition Keys(params string[] keys) => new(keys, [], []);

    private static ColorRuleDefinition Classes(params string[] classes) => new([], [], classes);

    private static ColorGrammar Hebrew(string strongs, string grammar) => new(true, ColorRuleMatcher.Roots(strongs), grammar);

    private static ColorGrammar Greek(string strongs, string grammar) => new(false, ColorRuleMatcher.Roots(strongs), grammar);

    [Theory]
    [InlineData("H4397H_A", "H4397H")]
    [InlineData("H5104G, H6578", "H5104G,H6578")]
    [InlineData("H9009/{H4397H}\\H9016", "H4397H")]
    [InlineData("G2424G", "G2424G")]
    public void The_root_keys_count_without_prefixes_and_instance(string column, string expected)
        => string.Join(',', ColorRuleMatcher.Roots(column)).ShouldBe(expected);

    [Theory]
    [InlineData("h259", "H0259")]
    [InlineData(" H4397h ", "H4397H")]
    [InlineData("G20447", "G20447")]
    [InlineData("4397", null)]
    public void Keys_are_normalized(string input, string? expected) => ColorRuleMatcher.NormalizeKey(input).ShouldBe(expected);

    [Fact]
    public void A_key_without_a_letter_matches_all_letters_one_with_a_letter_only_its_own()
    {
        ColorRuleMatcher.KeyMatches("H4397", "H4397G").ShouldBeTrue();
        ColorRuleMatcher.KeyMatches("H4397H", "H4397G").ShouldBeFalse();
        ColorRuleMatcher.KeyMatches("H0439", "H4397").ShouldBeFalse();
    }

    [Fact]
    public void An_excluded_key_ends_the_rule_also_within_a_class()
    {
        var rule = new ColorRuleDefinition(["H0259"], ["H0259"], ["cardinal"]);

        ColorRuleMatcher.Match(rule, Hebrew("H0259", "HAcmsa")).ShouldBe(ColorRuleHit.None);
    }

    [Fact]
    public void A_named_key_counts_as_key_hit_although_a_class_matches_too()
    {
        var rule = new ColorRuleDefinition(["H8147"], [], ["cardinal"]);

        ColorRuleMatcher.Match(rule, Hebrew("H8147", "HAcfdc")).ShouldBe(ColorRuleHit.ByKey);
        ColorRuleMatcher.Match(rule, Hebrew("H7969", "HAcfsa")).ShouldBe(ColorRuleHit.ByClass);
        ColorRuleMatcher.Match(rule, Hebrew("H0996", "HR")).ShouldBe(ColorRuleHit.None);
    }

    [Fact]
    public void Jesus_and_Jah_are_no_persons_but_their_namesakes_and_keys_are_hit()
    {
        var persons = Classes("person");

        ColorRuleMatcher.Match(persons, Greek("G2424G", "N-GSM-P")).ShouldBe(ColorRuleHit.None);
        ColorRuleMatcher.Match(persons, Hebrew("H3050", "HNpm")).ShouldBe(ColorRuleHit.None);
        ColorRuleMatcher.Match(Classes("place"), Hebrew("H0410H", "HNpl")).ShouldBe(ColorRuleHit.None);
        ColorRuleMatcher.Match(persons, Greek("G2424H", "N-GSM-P")).ShouldBe(ColorRuleHit.ByClass);
        ColorRuleMatcher.Match(Keys("G2424G"), Greek("G2424G", "N-GSM-P")).ShouldBe(ColorRuleHit.ByKey);
    }

    [Theory]
    [InlineData("person", true, "HC/Npf", true)]
    [InlineData("place", true, "HR/Npl", true)]
    [InlineData("people", true, "HTd/Ngmsa", true)]
    [InlineData("person", true, "HNpt", false)]
    [InlineData("person", false, "N-NSM-P", true)]
    [InlineData("person", false, "N-NSM-PG", false)]
    [InlineData("people", false, "A-NPM-LG", true)]
    [InlineData("place", false, "N-ASF-L", true)]
    [InlineData("place", false, "N-ASF-T", false)]
    public void The_classes_of_names_come_from_the_grammar_code(string wordClass, bool hebrew, string grammar, bool expected)
        => ColorRuleMatcher.InClass(wordClass, new ColorGrammar(hebrew, ["H0001"], grammar)).ShouldBe(expected);

    [Fact]
    public void Function_words_are_left_out_unless_nothing_remains()
    {
        ColorRuleMatcher.ContentWords(["ART", "NN", "KON"], w => w).ShouldBe(["NN"]);
        ColorRuleMatcher.ContentWords(["APPRART", "PPER", "PTKNEG"], w => w).Count.ShouldBe(3);
        ColorRuleMatcher.ContentWords(new[] { "PRELS", "x" }, w => w == "x" ? null : w).ShouldBe(["x"]);
    }

    [Fact]
    public void An_exception_with_the_hash_of_the_word_excludes_the_occurrence()
    {
        ColorSourceWordRow Word(int position) => new() { LxxRefId = 1, Position = position, Text = "a", Strongs = "H4397H" };
        ColorExceptionRow[] exceptions =
        [
            new() { LxxRefId = 1, Position = 1, WordHash = SourceKey.Hash("a") },
            new() { LxxRefId = 1, Position = 2, WordHash = "00000000" },
        ];

        ColorRuleEvaluator.Occurrences(true, Keys("H4397H"), exceptions, [Word(1), Word(2)]).Select(o => o.Excluded).ShouldBe([true, false]);
    }
}
