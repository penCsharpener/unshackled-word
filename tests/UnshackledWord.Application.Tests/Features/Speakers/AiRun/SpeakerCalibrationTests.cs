using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Domain.Models.Study;
using static UnshackledWord.Application.Tests.Features.Speakers.AiRun.SpeakerAiRunFixtures;

namespace UnshackledWord.Application.Tests.Features.Speakers.AiRun;

public class SpeakerCalibrationTests
{
    private static SpeakerQuoteRow Quote(int verse, int speaker, int words = 5, string origin = "span", bool alternative = false, bool shared = false) =>
        new() { HebRefId = verse, SpeakerId = speaker, Words = words, Origin = origin, Alternative = alternative, Shared = shared };

    /// <summary>100 chapters per testament, each with three dialogue verses and, further down, a turn beside another speaker.</summary>
    private static List<SpeakerQuoteRow> Bible(int chapters = 100)
    {
        var rows = new List<SpeakerQuoteRow>();
        foreach (var book in (int[])[1, 40])
        {
            for (var chapter = 1; chapter <= chapters; chapter++)
            {
                var start = book * 1_000_000 + chapter * 1000;
                for (var verse = 101; verse <= 103; verse++)
                {
                    rows.Add(Quote(start + verse, David));
                    rows.Add(Quote(start + verse, Saul));
                }

                rows.Add(Quote(start + 200, David));
                rows.Add(Quote(start + 201, Saul));
            }
        }

        return rows;
    }

    [Fact]
    public void The_same_data_gives_the_same_verses_with_the_quotas_and_at_most_two_per_chapter()
    {
        var data = new SpeakerCalibrationData(Bible(), []);

        var set = SpeakerCalibrationSet.Select(data);
        set.Select(v => v.HebRefId).ShouldBe(SpeakerCalibrationSet.Select(data with { Quotes = Bible().AsEnumerable().Reverse().ToList() }).Select(v => v.HebRefId));

        set.Count.ShouldBe(100);
        set.Select(v => v.HebRefId).ShouldBeInOrder();
        set.GroupBy(v => v.HebRefId / 1000).ShouldAllBe(c => c.Count() <= 2);
        var dialogue = set.Where(v => v.HebRefId % 1000 < 200).ToList();
        dialogue.Count(v => v.HebRefId < 40_000_000).ShouldBe(40);
        dialogue.Count(v => v.HebRefId > 40_000_000).ShouldBe(30);
        set.Except(dialogue).Count(v => v.HebRefId < 40_000_000).ShouldBe(15);
        set.ShouldAllBe(v => v.NamedSpeakerIds.Count == 2);
    }

    [Fact]
    public void Uncertain_tagged_and_example_verses_are_never_asked()
    {
        List<SpeakerQuoteRow> rows =
        [
            Quote(1001001, David), Quote(1001001, Saul),
            Quote(1002001, David), Quote(1002001, Saul, origin: "verse"),
            Quote(1003001, David), Quote(1003001, Saul, alternative: true),
            Quote(1004001, David), Quote(1004001, Saul, shared: true),
            Quote(1005001, David), Quote(1005001, Saul),
            Quote(7006012, David), Quote(7006012, Saul),
            Quote(43008041, David), Quote(43008041, Saul),
            // a turn needs three words and another speaker next to it
            Quote(1006001, David, 2), Quote(1006002, Saul, 2),
            Quote(1007001, David), Quote(1007002, David),
        ];

        SpeakerCalibrationSet.Select(new SpeakerCalibrationData(rows, [1005001])).Select(v => v.HebRefId).ShouldBe([1001001]);
    }

    [Fact]
    public void A_verse_with_one_speaker_also_names_the_nearest_other_speaker_of_its_chapter()
    {
        List<SpeakerQuoteRow> rows = [Quote(1001001, God), Quote(1001004, David), Quote(1001005, David), Quote(1001008, Saul), Quote(1002001, Abraham)];

        SpeakerCalibrationSet.Named(rows, [1001005]).Single().NamedSpeakerIds.ShouldBe([David, Saul]);
    }

    [Fact]
    public void No_mark_of_a_withheld_task_names_the_speaker_of_an_asked_speech()
    {
        SpeakerPackageVerse[] verses =
        [
            Verse(9001001, "a", ("x", Says(Saul)), ("y", Says(David)), ("z", Says(David))),
            Verse(9001002, "b", ("u v", Says(David)), ("er sprach", Narrator), ("w", Says(Saul))),
            Verse(9001003, "c", ("s t", Says(Saul)), ("n", Narrator), ("r", Says(Saul))),
        ];
        var passage = new SpeakerRunPassage(9, 1, 2, 2);

        var withheld = SpeakerCalibrationSet.Withheld(verses, passage);
        var task = SpeakerPackage.BuildTask(Input(verses, passage, SpeakerRunSelections.Calibration) with { Withheld = withheld, NamedSpeakerIds = [David, Saul] })!;

        task.Verses[0].Text.ShouldBe("[saul~] x [open] y z");
        task.Verses[1].Text.ShouldBe("[?] 1:u 2:v [narrator~] 3:er 4:sprach [?] 5:w");
        task.Verses[2].Text.ShouldBe("[open] s t [narrator~] n [saul~] r");
        task.Speakers.Count(s => s.Named).ShouldBe(2);
    }

    // verse 2: David says 1-4, the narrator 5-6, Saul 7-10
    private static SpeakerPackageTask Task_()
    {
        SpeakerPackageVerse[] verses = [Verse(9001002, "b", ("a b c d", Says(David)), ("e f", Narrator), ("g h i j", Says(Saul)))];
        return SpeakerPackage.BuildTask(Input(verses, new SpeakerRunPassage(9, 1, 2, 2), SpeakerRunSelections.Calibration))!;
    }

    private static SpeakerAnswerItem Says_(int from, int to, int speaker) => new(SpeakerItemKinds.Speaker, from, to, speaker);

    private static SpeakerScore Score(params SpeakerAnswerItem[] items) => SpeakerCalibrationScore.Score(Task_(), items);

    [Fact]
    public void Matching_answers_pass()
    {
        var score = Score(Says_(1, 4, David), Says_(7, 10, Saul));

        (score.Words, score.Matching, score.Speeches, score.SpeechesRight, score.Differences.Count).ShouldBe((8, 8, 2, 2, 0));
        SpeakerCalibrationScore.Passed(score).ShouldBeTrue();
    }

    [Fact]
    public void A_word_short_at_an_end_is_a_border_and_a_narrator_in_the_middle_is_wrong()
    {
        var score = Score(Says_(1, 3, David), new(SpeakerItemKinds.Narrator, 4, 4), Says_(7, 7, Saul), new(SpeakerItemKinds.Narrator, 8, 8), Says_(9, 10, Saul));

        (score.Matching, score.Border, score.Wrong, score.Unknown).ShouldBe((6, 1, 1, 0));
        score.Differences.Select(d => (d.Kind, d.From, d.To, d.Words)).ShouldBe([("border", 4, 4, "d"), ("wrong", 8, 8, "h")]);
        SpeakerCalibrationScore.Agreement(score).ShouldBe(0.75);
    }

    [Fact]
    public void Swapped_speakers_are_wrong()
    {
        var score = Score(Says_(1, 4, Saul), Says_(7, 10, David));

        (score.Matching, score.Wrong, score.Border, score.SpeechesRight).ShouldBe((0, 8, 0, 0));
    }

    [Fact]
    public void Unknown_and_missing_answers_do_not_count_for_the_agreement_but_limit_the_pass()
    {
        var score = Score(Says_(1, 4, David), new(SpeakerItemKinds.Unknown, 7, 8), new(SpeakerItemKinds.Invalid, 9, 10));

        (score.Matching, score.Unknown, score.Wrong).ShouldBe((4, 4, 0));
        SpeakerCalibrationScore.Agreement(score).ShouldBe(1);
        SpeakerCalibrationScore.Passed(score).ShouldBeFalse();
    }

    [Fact]
    public void Added_narrator_words_are_a_border_and_count_in_neither_number()
    {
        var score = Score(Says_(1, 6, David), Says_(7, 10, Saul));

        (score.Words, score.Matching, score.Border).ShouldBe((8, 8, 2));
        score.Differences.Single().Expected.ShouldBeNull();
        SpeakerCalibrationScore.Agreement(score).ShouldBe(1);
    }

    [Fact]
    public void A_stored_item_leaves_out_what_was_confirmed_meanwhile_and_skips_what_the_source_says()
    {
        SpeakerPackageVerse[] verses = [Verse(9001002, "b", ("a b", Open()), ("c d", Open()), ("e f", Says(Saul, David)))];
        var task = SpeakerPackage.BuildTask(Input(verses, new SpeakerRunPassage(9, 1, 2, 2), SpeakerRunSelections.Range))!;
        var originals = task.Words.Select(w => new ChapterOriginalWordRow { Id = w.Value.StepWordId, HebRefId = w.HebRefId, Position = w.Value.Position }).ToList();
        var fresh = task.Words.Select(w => w.Value with { }).ToList();
        fresh[1].HasTag = true;
        fresh[2].HasTag = fresh[3].HasTag = true;

        var plan = SpeakerItemPlanner.Plan(task, [Says_(1, 2, David), Says_(3, 4, Saul), Says_(5, 6, Saul)], fresh, originals);

        plan.Items.Select(i => (i.Words.Count, i.Changes.Count)).ShouldBe([(1, 1), (2, 2)]);
        plan.Result.ShouldBe(new SpeakerPassageResult(6, Proposed: 2, Overtaken: 1));

        // where the source says the same and names no alternative, nothing is stored
        SpeakerPackageVerse[] sure = [Verse(9001002, "b", ("a b", Says(Saul)))];
        var same = SpeakerPackage.BuildTask(Input(sure, new SpeakerRunPassage(9, 1, 2, 2), SpeakerRunSelections.Range))!;
        var result = SpeakerItemPlanner.Plan(same, [Says_(1, 2, Saul)], same.Words.Select(w => w.Value).ToList(), originals);
        (result.Items.Count, result.Result.Same).ShouldBe((0, 2));
    }
}
