using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Tests.Macula;

/// <summary>Roadmap 0033.4: normalization and the per-verse longest-common-subsequence alignment of MACULA words with STEP words.</summary>
public class MaculaStepAlignerTests
{
    [Theory]
    [InlineData("Ἀποκάλυψις", "αποκαλυψισ")]
    [InlineData("Χριστοῦ,", "χριστου")]
    [InlineData("Θεός,", "θεοσ")]
    [InlineData("δι’", "δι")]
    [InlineData("ἀληθείᾳ.", "αληθεια")]
    public void Greek_is_stripped_of_accents_case_punctuation_and_final_sigma(string text, string expected)
        => MaculaStepAligner.NormalizeGreek(text).ShouldBe(expected);

    [Fact]
    public void Greek_forms_that_differ_only_in_marks_normalize_equal()
        => MaculaStepAligner.NormalizeGreek("Ὁ").ShouldBe(MaculaStepAligner.NormalizeGreek("ὁ"));

    [Theory]
    [InlineData("בְּרֵאשִׁ֖ית", "בראשית")]
    [InlineData("הָֽאָרֶץ׃", "הארצ")]
    [InlineData("דָוִ֑ד", "דוד")]
    [InlineData("אֵ֥ת־", "את")]
    public void Hebrew_keeps_only_consonants_and_folds_final_forms(string text, string expected)
        => MaculaStepAligner.NormalizeHebrew(text).ShouldBe(expected);

    [Fact]
    public void Hebrew_final_letters_equal_their_medial_forms()
    {
        MaculaStepAligner.NormalizeHebrew("ךםןףץ").ShouldBe("כמנפצ");
        MaculaStepAligner.NormalizeHebrew("שָׁמַ֖יִם").ShouldBe(MaculaStepAligner.NormalizeHebrew("שמים"));
    }

    [Fact]
    public void Match_skips_a_word_only_the_STEP_text_has_and_keeps_the_order()
    {
        // MACULA lacks the TR-only word "x" in the middle
        var result = MaculaStepAligner.Match(["a", "b", "c"], ["a", "x", "b", "c"]);

        result.ShouldBe([0, 2, 3]);
    }

    [Fact]
    public void Match_leaves_a_word_only_MACULA_has_unmatched()
    {
        MaculaStepAligner.Match(["a", "y", "b"], ["a", "b"]).ShouldBe([0, -1, 1]);
    }

    [Fact]
    public void Match_pairs_repeated_words_in_order()
    {
        // καὶ ... καὶ: the second MACULA καὶ must pair with the second STEP καὶ, although the STEP text has an extra word before it
        MaculaStepAligner.Match(["k", "b", "k", "c"], ["k", "b", "z", "k", "c"]).ShouldBe([0, 1, 3, 4]);
    }

    [Fact]
    public void Match_never_pairs_empty_normalized_words()
    {
        MaculaStepAligner.Match(["", "a"], ["", "a"]).ShouldBe([-1, 1]);
    }

    [Fact]
    public void Match_of_nothing_is_empty()
    {
        MaculaStepAligner.Match([], ["a"]).ShouldBeEmpty();
        MaculaStepAligner.Match(["a"], []).ShouldBe([-1]);
    }

    [Fact]
    public void Hebrew_morphemes_are_joined_per_word_and_every_token_of_a_word_gets_the_STEP_word()
    {
        // Gen 1:1 word 1 = בְּ + רֵאשִׁית (two morphemes), word 2 = בָּרָא
        MaculaAlignToken[] tokens =
        [
            new("o010010010011", 1, 1, 1, "בְּ"),
            new("o010010010012", 1, 1, 1, "רֵאשִׁ֖ית"),
            new("o010010010021", 1, 1, 2, "בָּרָ֣א"),
        ];
        StepAlignWord[] step = [new(1, 1, 1, "בְּרֵאשִׁ֖ית"), new(2, 1, 1, "בָּרָ֣א")];

        var words = MaculaStepAligner.GroupWords(tokens);
        words.Select(w => w.TokenIds.Count).ShouldBe([2, 1]);

        var (book, tokenIds, stepIds) = MaculaAlignmentService.AlignBook(1, tokens, step, hebrew: true);

        tokenIds.ShouldBe(["o010010010011", "o010010010012", "o010010010021"]);
        stepIds.ShouldBe([1, 1, 2]);
        (book.MaculaWords, book.MaculaAligned, book.StepWords, book.StepAligned).ShouldBe((2, 2, 2, 2));
    }

    [Fact]
    public void Words_without_a_counterpart_get_null_and_the_counts_show_it()
    {
        // Greek: STEP (TR) has an extra word, MACULA a word STEP spells differently
        MaculaAlignToken[] tokens =
        [
            new("n1", 1, 1, 1, "Ἐν"),
            new("n2", 1, 1, 2, "ἀρχῇ"),
            new("n3", 1, 1, 3, "ἦν"),
        ];
        StepAlignWord[] step = [new(10, 1, 1, "ἐν"), new(11, 1, 1, "τῇ"), new(12, 1, 1, "ἀρχῇ"), new(13, 1, 1, "ἐστιν")];

        var (book, _, stepIds) = MaculaAlignmentService.AlignBook(43, tokens, step, hebrew: false);

        stepIds.ShouldBe([10, 12, null]);
        (book.MaculaWords, book.MaculaAligned, book.StepWords, book.StepAligned).ShouldBe((3, 2, 4, 2));
        book.Code.ShouldBe("JHN");
    }

    [Fact]
    public void A_verse_without_STEP_words_stays_unaligned_and_STEP_verses_are_matched_by_chapter_and_verse()
    {
        MaculaAlignToken[] tokens = [new("n1", 1, 1, 1, "α"), new("n2", 1, 2, 1, "β")];
        StepAlignWord[] step = [new(7, 1, 2, "β")];

        var (_, _, stepIds) = MaculaAlignmentService.AlignBook(40, tokens, step, hebrew: false);

        stepIds.ShouldBe([null, 7]);
    }

    [Fact]
    public void Book_codes_round_trip()
    {
        MaculaBookCodes.GetCode(1).ShouldBe("GEN");
        MaculaBookCodes.GetCode(66).ShouldBe("REV");
        MaculaBookCodes.TryGetId(MaculaBookCodes.GetCode(43), out var id).ShouldBeTrue();
        id.ShouldBe(43);
    }

    [Theory]
    [InlineData("לָמַֽס׃ ס", "לָמַֽס׃")]
    [InlineData("פ", "פ")]
    [InlineData("אֵ֥ת", "אֵ֥ת")]
    public void Section_marks_after_a_hebrew_word_are_ignored(string step, string expected) =>
        MaculaStepAligner.WithoutSectionMarks(step).ShouldBe(expected);

    [Fact]
    public void The_last_word_of_lamentations_1_1_aligns_although_STEP_appends_a_samek()
    {
        var words = MaculaStepAligner.GroupWords(
        [
            new("o250010010131", 1, 1, 13, "הָיְתָ֖ה"),
            new("o250010010141", 1, 1, 14, "לָ"),
            new("o250010010142", 1, 1, 14, "מַֽס"),
        ]);

        MaculaStepAligner.AlignVerse(words, [new(265114, 1, 1, "הָיְתָ֖ה"), new(265115, 1, 1, "לָמַֽס׃ ס")], hebrew: true).StepWordIds.ShouldBe([265114, 265115]);
    }
}
