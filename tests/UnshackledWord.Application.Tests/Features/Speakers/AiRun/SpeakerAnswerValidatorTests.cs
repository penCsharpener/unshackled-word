using UnshackledWord.Application.Features.Speakers.AiRun;
using static UnshackledWord.Application.Tests.Features.Speakers.AiRun.SpeakerAiRunFixtures;

namespace UnshackledWord.Application.Tests.Features.Speakers.AiRun;

/// <summary>One test per row of the table "Answer" in 05a.</summary>
public class SpeakerAnswerValidatorTests
{
    // numbers: 1-5 narrator, 6-7 asked, 8-9 narrator, 10-11 asked, 12 Jesus by the source
    private static SpeakerRequestTask Request(string id = "1", int book = 43)
    {
        var verse = Verse(book * 1_000_000 + 1001, "Jesus und David.",
            ("a b c d e", Narrator), ("f g", Open(Jesus, David)), ("h i", Narrator), ("j k", Open()), ("l", Says(Jesus)));

        return new SpeakerRequestTask(id, SpeakerPackage.BuildTask(Input([verse], new SpeakerRunPassage(book, 1, 1, 1)))!);
    }

    private const string Fields = ",\"confidence\":\"high\",\"reason\":\"Grund\"";

    private static string Range(int from, int to, string speaker, string extra = Fields) => $"{{\"from\":{from},\"to\":{to},\"speaker\":\"{speaker}\"{extra}}}";

    private static string Answer(params string[] ranges) => $$"""{"tasks":[{"id":"1","ranges":[{{string.Join(',', ranges)}}]}]}""";

    private static SpeakerAnswerCheck Check(string answer, bool final = false, params SpeakerRequestTask[] requests) =>
        SpeakerAnswerValidator.Check(requests.Length == 0 ? [Request()] : requests, answer, SpeakerAiRunFixtures.Speakers.Values.ToList(), final);

    private static SpeakerTaskResult Single(params string[] ranges) => Check(Answer(ranges)).Tasks.Single();

    [Fact]
    public void A_complete_answer_is_accepted()
    {
        var result = Single(Range(6, 7, "david"), Range(10, 11, "narrator"));

        result.Accepted.ShouldBeTrue();
        result.Items.ShouldBe(
        [
            new SpeakerAnswerItem(SpeakerItemKinds.Speaker, 6, 7, David, null, "high", "Grund"),
            new SpeakerAnswerItem(SpeakerItemKinds.Narrator, 10, 11, null, null, "high", "Grund"),
        ]);
    }

    [Theory]
    [InlineData("DAVID")]
    [InlineData("[david~]")]
    [InlineData("david!")]
    [InlineData("David")]
    public void Keys_are_repaired(string speaker) => Single(Range(6, 7, speaker), Range(10, 11, "unknown")).Items[0].SpeakerId.ShouldBe(David);

    [Fact]
    public void The_German_name_is_repaired_when_it_is_in_the_list() => Single(Range(6, 7, "Gott"), Range(10, 11, "unknown")).Accepted.ShouldBe(Request().Task.Speakers.Any(s => s.Key == "god"));

    [Fact]
    public void Half_a_surrogate_pair_costs_only_its_own_field()
    {
        var result = Single(Range(6, 7, "david", ",\"confidence\":\"high\",\"reason\":\"\\ud800\""), Range(10, 11, "narrator"));

        result.Accepted.ShouldBeTrue();
        result.Items[0].Reason.ShouldBeNull();
        Should.NotThrow(() => Check("""{"tasks":[{"id":"\ud800","ranges":[]}]}"""));
        Should.NotThrow(() => Single(Range(6, 7, "\\udfff"), Range(10, 11, "narrator")));
    }

    [Fact]
    public void Adjacent_ranges_of_one_speaker_are_joined_with_the_first_reason()
    {
        var result = Single(Range(6, 6, "david"), Range(7, 7, "david", ",\"confidence\":\"low\",\"reason\":\"zweiter\""), Range(10, 11, "david"));

        result.Items.Select(i => (i.From, i.To, i.Reason, i.Confidence)).ShouldBe([(6, 7, "Grund", "low"), (10, 11, "Grund", "high")]);
    }

    [Fact]
    public void Texts_are_cut_and_cleaned_and_confidence_defaults_to_low()
    {
        var reason = new string('x', 250);
        var result = Single(Range(6, 7, "unknown", $",\"name\":\"{new string('n', 90)}\",\"reason\":\"a\\n\\u0007b{reason}\""), Range(10, 11, "david", ",\"confidence\":\"sure\""));

        result.Items[0].Name!.Length.ShouldBe(80);
        result.Items[0].Reason!.Length.ShouldBe(200);
        result.Items[0].Reason!.ShouldStartWith("a bx");
        result.Items.Select(i => i.Confidence).ShouldBe(["low", "low"]);
    }

    [Fact]
    public void A_key_outside_the_list_is_accepted_and_unknown_keeps_its_name()
    {
        var request = Request();
        request.Task.Speakers.ShouldNotContain(s => s.Key == "saul");

        var result = Single(Range(6, 7, "saul"), Range(10, 11, "unknown", ",\"name\":\"David\""));

        result.Items[0].SpeakerId.ShouldBe(Saul);
        (result.Items[1].Kind, result.Items[1].SpeakerId, result.Items[1].Name).ShouldBe((SpeakerItemKinds.Unknown, null, "David"));
    }

    [Theory]
    [InlineData(6, 7, "nobody", "unknown key 'nobody'")]
    [InlineData(0, 7, "david", "numbers must be 1 to 12")]
    [InlineData(6, 13, "david", "numbers must be 1 to 12")]
    [InlineData(7, 6, "david", "from not after to")]
    public void A_wrong_range_is_refused(int from, int to, string speaker, string problem)
    {
        var result = Single(Range(from, to, speaker), Range(10, 11, "david"));

        result.Problem!.ShouldContain(problem);
        result.Problem!.ShouldContain("Asked numbers without a range: 6-7.");
        result.Items.ShouldBeEmpty();
    }

    [Fact]
    public void Overlap_and_missing_numbers_are_refused()
    {
        Single(Range(6, 7, "david"), Range(7, 7, "saul"), Range(10, 11, "david")).Problem!.ShouldContain("must not overlap");
        Single(Range(6, 7, "david"), Range(10, 10, "david")).Problem!.ShouldBe("Asked numbers without a range: 11.");
    }

    [Fact]
    public void A_range_over_the_narrator_between_two_blocks_is_refused() =>
        Single(Range(6, 11, "david")).Problem!.ShouldContain("split at the words of the narrator");

    [Fact]
    public void A_speaker_may_take_three_narrator_words_at_each_end()
    {
        Single(Range(3, 7, "david"), Range(8, 11, "saul")).Accepted.ShouldBeTrue();
        Single(Range(2, 7, "david"), Range(10, 11, "david")).Accepted.ShouldBeFalse();
        Single(Range(5, 7, "narrator"), Range(10, 11, "david")).Accepted.ShouldBeFalse();
        Single(Range(5, 7, "unknown"), Range(10, 11, "david")).Accepted.ShouldBeFalse();
        // 12 is marked [jesus~]
        Single(Range(6, 7, "david"), Range(10, 12, "david")).Accepted.ShouldBeFalse();
        Single(Range(1, 2, "david"), Range(6, 7, "david"), Range(10, 11, "david")).Problem!.ShouldContain("holds no asked word");
    }

    [Fact]
    public void Jesus_is_refused_in_the_Old_Testament()
    {
        var check = Check(Answer(Range(6, 7, "jesus"), Range(10, 11, "david")), false, Request(book: 1));

        check.Tasks[0].Problem!.ShouldContain("Old Testament");
        Single(Range(6, 7, "jesus"), Range(10, 11, "david")).Accepted.ShouldBeTrue();
    }

    [Fact]
    public void Extra_and_repeated_task_ids_are_ignored()
    {
        var good = $"{Range(6, 7, "david")},{Range(10, 11, "david")}";
        var answer = $$"""{"tasks":[{"id":"1","ranges":[{{good}}]},{"id":"1","ranges":[]},{"id":"9","ranges":[]}]}""";

        var check = Check(answer);

        check.Tasks.Single().Accepted.ShouldBeTrue();
        check.IgnoredTaskIds.ShouldBe(["1", "9"]);
    }

    [Fact]
    public void The_retry_contains_only_refused_and_missing_tasks_with_their_problem()
    {
        var answer = $$"""{"tasks":[{"id":"1","ranges":[{{Range(6, 7, "david")}},{{Range(10, 11, "david")}}]},{"id":"2","ranges":[]}]}""";

        var retry = Check(answer, false, Request("1"), Request("2"), Request("3")).Retry();

        retry.Select(r => (r.Id, r.Problem)).ShouldBe([("2", "Asked numbers without a range: 6-7,10-11."), ("3", SpeakerAnswerValidator.NoAnswer)]);
        SpeakerPackage.Json(retry).ShouldContain("\"problem\":\"No answer for this task.\"");
    }

    [Fact]
    public void The_problem_is_at_most_300_characters()
    {
        Single(Enumerable.Range(20, 30).Select(n => Range(n, n, "david")).ToArray()).Problem!.Length.ShouldBe(300);
    }

    [Theory]
    [InlineData("{\"tasks\":[{\"id\":\"1\",\"ran")]
    [InlineData("Sorry.")]
    [InlineData("[]")]
    [InlineData("{\"tasks\":{}}")]
    public void An_unreadable_answer_is_reported(string answer)
    {
        var check = Check(answer);

        check.Unreadable.ShouldBeTrue();
        check.Tasks.Single().Problem.ShouldBe(SpeakerAnswerValidator.NoJson);
        Check(answer, final: true).Tasks.Single().Items.Select(i => (i.Kind, i.From, i.To)).ShouldBe(
            [(SpeakerItemKinds.Invalid, 6, 7), (SpeakerItemKinds.Invalid, 10, 11)]);
    }

    [Fact]
    public void The_second_answer_keeps_the_valid_ranges_and_marks_the_rest_invalid_per_block()
    {
        var items = Check(Answer(Range(6, 6, "david"), Range(10, 11, "nobody")), final: true).Tasks.Single().Items;

        items.Select(i => (i.Kind, i.From, i.To)).ShouldBe(
            [(SpeakerItemKinds.Speaker, 6, 6), (SpeakerItemKinds.Invalid, 7, 7), (SpeakerItemKinds.Invalid, 10, 11)]);
        items[1].Reason!.ShouldContain("unknown key");
        items[1].Confidence.ShouldBeNull();
    }
}
