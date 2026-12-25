using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Seeding.Speakers;

namespace UnshackledWord.Tooling.SeedDb.Tests.Speakers;

public class SpeakerAssignerTests
{
    private const int Jesus = 1;
    private const int God = 2;

    private static readonly Dictionary<string, int> Ids = new() { ["Jesus"] = Jesus, ["God"] = God };
    private static readonly SpeakerVerse Verse = new(43, 1, 1);
    private static readonly SpeakerDialogueRule NoRepair = new([], Ids);

    private static SpeakerWord Word(string text, int depth, SpeakerMark? mark = null) => new(Verse, text, depth, mark);

    private static SpeakerMark By(int id) => new(id, []);

    private static SpeakerStepWord Step(int position, string text) => new(100 + position, 43001001, position, 0, 1, 1, text);

    private static List<SpeakerSourceRow> Assign(SpeakerWord[] words, SpeakerStepWord[] step, Dictionary<SpeakerVerse, int>? glyssen = null) =>
        SpeakerAssigner.AssignBook(43, words, step, glyssen ?? [], NoRepair).Rows;

    private static (int Position, int? Speaker, string Origin)[] Values(List<SpeakerSourceRow> rows) =>
        rows.Select(r => (r.Position, r.SpeakerId, r.Origin)).ToArray();

    [Fact]
    public void Narration_gets_no_row_a_span_its_speaker_and_a_quotation_without_span_stays_open()
    {
        var rows = Assign([Word("α", 1), Word("β", 2, By(Jesus)), Word("γ", 2)], [Step(1, "α"), Step(2, "β"), Step(3, "γ")]);

        Values(rows).ShouldBe([(2, Jesus, SpeakerOrigins.Span), (3, null, SpeakerOrigins.Open)]);
    }

    [Fact]
    public void A_step_word_without_counterpart_takes_the_speaker_both_neighbours_share()
    {
        var rows = Assign(
            [Word("α", 2, By(Jesus)), Word("γ", 2, By(Jesus)), Word("ε", 2, By(God))],
            [Step(1, "α"), Step(2, "β"), Step(3, "γ"), Step(4, "δ"), Step(5, "ε")]);

        rows.Select(r => r.Position).ShouldBe([1, 2, 3, 5]);
        rows[1].SpeakerId.ShouldBe(Jesus);
    }

    [Fact]
    public void Glyssen_fills_open_words_only()
    {
        var rows = Assign([Word("α", 1), Word("β", 2, By(God)), Word("γ", 2)], [Step(1, "α"), Step(2, "β"), Step(3, "γ")],
            new Dictionary<SpeakerVerse, int> { [Verse] = Jesus });

        Values(rows).ShouldBe([(2, God, SpeakerOrigins.Span), (3, Jesus, SpeakerOrigins.Verse)]);
    }

    [Fact]
    public void The_report_counts_source_words_and_step_words()
    {
        var report = SpeakerAssigner.AssignBook(43, [Word("α", 2, By(Jesus)), Word("χ", 2)], [Step(1, "α")], new Dictionary<SpeakerVerse, int>(), NoRepair).Report;

        report.ShouldBe(new SpeakerBookReport(43, 2, 1, 1, 0, 0));
    }

    [Theory]
    [InlineData("לָמַֽס׃ ס", "לָמַֽס׃")]
    [InlineData("פ", "פ")]
    [InlineData("אֵ֥ת", "אֵ֥ת")]
    public void Section_marks_after_a_hebrew_word_are_ignored(string step, string expected) =>
        SpeakerAssigner.WithoutSectionMarks(step).ShouldBe(expected);

    [Fact]
    public void Morphemes_are_joined_alternatives_collected_and_unknown_names_reported()
    {
        SpeakerListWord[] list = [new("1", "o1", Verse, 1, "וַ", 1), new("2", "o2", Verse, 1, "יְהִי", 2)];
        var span = new SpeakerSpan("k", "God/Nobody", "Jesus", "o2", "o2", Verse, Verse, Verse, Verse);
        var errors = new SortedSet<string>();

        var word = SpeakerAssigner.BuildWords(list, [new SpeakerSpanRange(span, 1, 1)], Ids, errors)[43].Single();

        (word.Text, word.Depth, word.Mark!.SpeakerId).ShouldBe(("וַיְהִי", 2, God));
        word.Mark.AltSpeakerIds.ShouldBe([Jesus]);
        errors.Single().ShouldContain("Nobody");
    }

    [Fact]
    public void A_span_of_the_narrator_names_nobody_and_is_no_error()
    {
        var span = new SpeakerSpan("k", "narrator-JHN", "", "o1", "o1", Verse, Verse, Verse, Verse);
        var errors = new SortedSet<string>();

        var words = SpeakerAssigner.BuildWords([new("1", "o1", Verse, 1, "α", 2)], [new SpeakerSpanRange(span, 0, 0)], Ids, errors)[43];

        words.Single().Mark.ShouldBeNull();
        errors.ShouldBeEmpty();
    }

    [Fact]
    public void Glyssen_names_one_speaker_only_from_sure_lines()
    {
        var other = new SpeakerVerse(43, 1, 2);
        var third = new SpeakerVerse(43, 1, 3);
        var errors = new SortedSet<string>();

        var single = SpeakerAssigner.SingleSpeakers(
        [
            new(Verse, "Jesus", "Normal"), new(Verse, "God", "Potential"), new(Verse, "narrator-JHN", "Normal"), new(Verse, "Needs Review", "Normal"),
            new(other, "God/Jesus", "Normal"),
            new(third, "Jesus", "Normal"), new(third, "Nobody", "Alternate"),
        ], Ids, errors);

        single.ShouldBe(new Dictionary<SpeakerVerse, int> { [Verse] = Jesus });
        errors.Single().ShouldContain("Nobody");
    }

    [Fact]
    public void The_report_file_holds_books_testament_totals_and_errors()
    {
        var text = SpeakerReport.Format([new(1, 10, 9, 5, 1, 2) { SpansKept = 3, SpansCorrected = 1, SpansOpened = 2 }, new(43, 4, 4, 1, 0, 0)], ["oops"]);

        text.Split('\n').ShouldBe(
        [
            "Book\tSourceWords\tAligned\tAlignedPercent\tWithSpeaker\tFilledFromGlyssen\tOpen\tSpansKept\tSpansCorrected\tSpansOpened",
            "GEN\t10\t9\t90.00\t5\t1\t2\t3\t1\t2", "JHN\t4\t4\t100.00\t1\t0\t0\t0\t0\t0", "OT\t10\t9\t90.00\t5\t1\t2\t3\t1\t2",
            "NT\t4\t4\t100.00\t1\t0\t0\t0\t0\t0", "# oops", "",
        ]);
    }
}
