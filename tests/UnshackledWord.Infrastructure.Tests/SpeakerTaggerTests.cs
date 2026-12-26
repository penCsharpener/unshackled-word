using Microsoft.Extensions.Logging.Abstractions;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Infrastructure.Speakers.AiRun;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0041.8b: one batch of <c>speaker-tag</c> with its retry, against a scripted client.</summary>
public class SpeakerTaggerTests
{
    private sealed class Scripted(params Func<AgentModelRequest, string>[] answers) : IAgentModelClient
    {
        public List<string> Requests { get; } = [];

        public Task<AgentModelResult> CompleteAsync(AgentModelRequest request, CancellationToken token)
        {
            Requests.Add(request.PackageJson);
            var json = answers[Requests.Count - 1](request);

            return Task.FromResult(new AgentModelResult { Json = json, InputTokens = 10, OutputTokens = 5 });
        }
    }

    private static SpeakerPackageTask Task_(int verse)
    {
        var word = new SpeakerStepValueRow { StepWordId = verse, LxxRefId = 43001000 + verse, Position = 1, Text = "a", Origin = "open" };
        return new SpeakerPackageTask(new SpeakerRunPassage(43, 1, verse, verse), [], [new SpeakerTaskVerse($"1,{verse}", true, "[?] 1:a", "a")],
            [new SpeakerTaskWord(1, 43001000 + verse, word, new SpeakerMark(SpeakerMarkKind.Asked))]);
    }

    private static string Answer(params string[] ids) =>
        "{\"tasks\":[" + string.Join(',', ids.Select(id => $$"""{"id":"{{id}}","ranges":[{"from":1,"to":1,"speaker":"narrator","confidence":"high","reason":"r"}]}""")) + "]}";

    private static async Task<List<(int Verse, string Kind)>> RunAsync(Scripted client, int tasks, int calls = int.MaxValue)
    {
        var answered = new List<(int, string)>();
        var tagger = new SpeakerTagger(Substitute.For<IAgentRunRepository>(), NullLogger<SpeakerTagger>.Instance);
        var made = 0;

        await tagger.AskAsync(new SpeakerBatch(client, new AgentProfile { Name = "test" }, new AgentPrompt("v1", "speaker-tag", "PREFIX"),
            new AgentRunRecord { Id = 1, Model = "test" }, Enumerable.Range(1, tasks).Select(Task_).ToList(), [], new SpeakerRunSpend(),
            (_, _) => Task.FromResult(made++ < calls),
            (task, items) =>
            {
                answered.AddRange(items.Select(i => (task.Passage.FromVerse, i.Kind)));
                return System.Threading.Tasks.Task.CompletedTask;
            }), TestContext.Current.CancellationToken);

        return answered;
    }

    [Fact]
    public async Task Only_refused_tasks_are_asked_again_and_what_stays_open_is_invalid()
    {
        var client = new Scripted(_ => Answer("1", "3"), _ => Answer());

        var answered = await RunAsync(client, 3);

        answered.ShouldBe([(1, "narrator"), (3, "narrator"), (2, "invalid")]);
        client.Requests[1].ShouldContain("\"id\":\"2\"");
        client.Requests[1].ShouldContain("problem");
        client.Requests[1].ShouldNotContain("\"id\":\"1\"");
    }

    [Fact]
    public async Task A_cut_off_answer_is_asked_again_in_two_halves()
    {
        var client = new Scripted(
            _ => throw new AgentModelException(AgentModelErrorKind.SchemaFailure, "cut off"),
            _ => Answer("1", "2"),
            _ => "not json");

        var answered = await RunAsync(client, 3);

        client.Requests.Count.ShouldBe(3);
        answered.ShouldBe([(1, "narrator"), (2, "narrator"), (3, "invalid")]);
    }

    [Fact]
    public async Task A_retry_that_may_not_be_made_leaves_the_refused_task_open()
    {
        var client = new Scripted(_ => Answer("1"));

        (await RunAsync(client, 2, calls: 1)).ShouldBe([(1, "narrator")]);
    }
}
