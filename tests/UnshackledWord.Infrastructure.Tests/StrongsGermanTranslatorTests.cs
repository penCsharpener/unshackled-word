using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Infrastructure.StrongsGerman;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0036.2 with a stub model: accepted answers become proposals, rejected ones are asked once more and never stored.</summary>
public class StrongsGermanTranslatorTests
{
    private static readonly AgentProfile Profile = new() { Name = "stub", Kind = AgentProviderKinds.Ollama, BaseUrl = "http://localhost:11434", Model = "m1" };
    private static readonly AgentPrompt Prompt = new("strongs-german-v1", "strongs-german", "PREFIX");
    private static readonly AgentRunRecord Run = new() { Id = 7, AiUserId = 3, Model = "m1" };

    private static StrongsGermanSource Source(string kind, string english, string key = "H1254") => new(key, kind, english, english);

    private sealed class StubModel : IAgentModelClient
    {
        private readonly Queue<string> _answers;

        public StubModel(params string[] answers) => _answers = new Queue<string>(answers);

        public List<AgentModelRequest> Requests { get; } = [];

        public Task<AgentModelResult> CompleteAsync(AgentModelRequest request, CancellationToken token)
        {
            Requests.Add(request);

            return Task.FromResult(new AgentModelResult { Json = _answers.Dequeue(), InputTokens = 100, OutputTokens = 50, Model = "m1" });
        }
    }

    private static (StrongsGermanTranslator Translator, IStrongsGermanTextRepository Texts, IAgentRunRepository Runs) Create()
    {
        var texts = Substitute.For<IStrongsGermanTextRepository>();
        var runs = Substitute.For<IAgentRunRepository>();

        return (new StrongsGermanTranslator(texts, runs, NullLogger<StrongsGermanTranslator>.Instance), texts, runs);
    }

    [Fact]
    public async Task AcceptedAnswers_AreStoredAsAiProposals_WithHashModelAndRun()
    {
        var (translator, texts, runs) = Create();
        var model = new StubModel("""{"texts":[{"kind":"derivation","german":"eine Urwurzel;"},{"kind":"strongsDef","german":"erschaffen; (Qal) formen"}]}""");
        var sources = new[] { Source("derivation", "a primitive root;"), Source("strongsDef", "to create; (qal) to shape") };

        var result = await translator.TranslateAsync(model, Profile, Prompt, Run, "H1254", sources, CancellationToken.None);

        result.Items.ShouldAllBe(i => i.Proposed);
        result.Tokens.ShouldBe(150);
        model.Requests.Count.ShouldBe(1);
        model.Requests[0].StaticPrefix.ShouldBe("PREFIX");
        model.Requests[0].PackageJson.ShouldContain("a primitive root;");
        await texts.Received(1).UpsertProposalAsync(
            Arg.Is<StrongsGermanTextProposal>(p => p.Key == "H1254" && p.Kind == "derivation" && p.Text == "eine Urwurzel;" && p.Source == "ai" && p.SourceHash == sources[0].SourceHash
                && p.Model == "m1" && p.AgentRunId == 7 && p.UserId == 3),
            Arg.Any<CancellationToken>());
        await texts.Received(2).UpsertProposalAsync(Arg.Any<StrongsGermanTextProposal>(), Arg.Any<CancellationToken>());
        await runs.Received(1).AddRunUsageAsync(7, 100, 0, 50, Arg.Any<decimal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARejectedText_IsAskedOnceMoreWithTheProblem_AndStoredWhenTheSecondAnswerIsRight()
    {
        var (translator, texts, _) = Create();
        var model = new StubModel(
            """{"texts":[{"kind":"derivation","german":"von G2476"}]}""",
            """{"texts":[{"kind":"derivation","german":"von G1909 und G2476"}]}""");

        var result = await translator.TranslateAsync(model, Profile, Prompt, Run, "H1254", [Source("derivation", "from G1909 and G2476")], CancellationToken.None);

        result.Items.Single().Proposed.ShouldBeTrue();
        model.Requests.Count.ShouldBe(2);
        model.Requests[1].PackageJson.ShouldContain("problem");
        model.Requests[1].PackageJson.ShouldContain("Strong's numbers differ");
        await texts.Received(1).UpsertProposalAsync(Arg.Is<StrongsGermanTextProposal>(p => p.Text == "von G1909 und G2476"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ATextRejectedTwice_IsNotStored_AndOnlyThatTextIsAskedAgain()
    {
        var (translator, texts, _) = Create();
        var model = new StubModel(
            """{"texts":[{"kind":"derivation","german":"von G2476"},{"kind":"strongsDef","german":"erschaffen; (Qal) formen"}]}""",
            """{"texts":[{"kind":"derivation","german":"von G2476"}]}""");
        var sources = new[] { Source("derivation", "from G1909 and G2476"), Source("strongsDef", "to create; (qal) to shape") };

        var result = await translator.TranslateAsync(model, Profile, Prompt, Run, "H1254", sources, CancellationToken.None);

        result.Items.Single(i => i.Kind == "strongsDef").Proposed.ShouldBeTrue();
        var rejected = result.Items.Single(i => i.Kind == "derivation");
        rejected.Proposed.ShouldBeFalse();
        rejected.Reason!.ShouldStartWith("Strong's numbers differ");
        model.Requests[1].PackageJson.ShouldNotContain("strongsDef");
        await texts.DidNotReceive().UpsertProposalAsync(Arg.Is<StrongsGermanTextProposal>(p => p.Kind == "derivation"), Arg.Any<CancellationToken>());
        model.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ABrokenOrMissingAnswer_IsRejected_NotStored()
    {
        var (translator, texts, _) = Create();
        var model = new StubModel("not json at all", """{"texts":[]}""");

        var result = await translator.TranslateAsync(model, Profile, Prompt, Run, "H1254", [Source("strongsDef", "to create; (qal) to shape")], CancellationToken.None);

        result.Items.Single().Reason.ShouldBe("No answer for this text.");
        await texts.DidNotReceive().UpsertProposalAsync(Arg.Any<StrongsGermanTextProposal>(), Arg.Any<CancellationToken>());
    }
}
