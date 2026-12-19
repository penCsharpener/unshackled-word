using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Infrastructure.GrammarForms.Glosses;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0037.7 with a stub model: accepted glosses become AI proposals, rejected codes are asked once more, missing/extra/empty answers are never stored.</summary>
public class FormGlosserTests
{
    private static readonly AgentProfile Profile = new() { Name = "stub", Kind = AgentProviderKinds.Ollama, BaseUrl = "http://localhost:11434", Model = "m1" };
    private static readonly AgentPrompt Prompt = new("form-gloss-v1", "form-gloss", "PREFIX");
    private static readonly AgentRunRecord Run = new() { Id = 9, AiUserId = 4, Model = "m1" };

    private static readonly FormGlossGroupPlan Luo = new("G3089 λύω", "λύω", "grc", "verb", ["lösen"], null,
    [
        new FormGlossCode("V-AAI-3S", "", "Verb Aorist Aktiv Indikativ 3. Person Singular", "ἔλυσεν"),
        new FormGlossCode("V-PAI-1P", "", "Verb Präsens Aktiv Indikativ 1. Person Plural", "λύομεν"),
    ]);

    private sealed class StubModel(params string[] answers) : IAgentModelClient
    {
        private readonly Queue<string> _answers = new(answers);

        public List<AgentModelRequest> Requests { get; } = [];

        public Task<AgentModelResult> CompleteAsync(AgentModelRequest request, CancellationToken token)
        {
            Requests.Add(request);

            return Task.FromResult(new AgentModelResult { Json = _answers.Dequeue(), InputTokens = 100, OutputTokens = 40, Model = "m1" });
        }
    }

    private static (FormGlosser Glosser, IFormGlossRepository Glosses, IAgentRunRepository Runs) Create()
    {
        var glosses = Substitute.For<IFormGlossRepository>();
        var runs = Substitute.For<IAgentRunRepository>();

        return (new FormGlosser(glosses, runs, NullLogger<FormGlosser>.Instance), glosses, runs);
    }

    [Fact]
    public async Task EveryCodeAnswered_IsStoredAsAiProposal_WithRunAndAiUser()
    {
        var (glosser, glosses, runs) = Create();
        var model = new StubModel("""{"glosses":[{"code":"V-AAI-3S","gloss":"er/sie/es löste"},{"code":"V-PAI-1P","gloss":"wir lösen"}]}""");

        var result = await glosser.GlossAsync(model, Profile, Prompt, Run, Luo, CancellationToken.None);

        result.Items.ShouldAllBe(i => i.Proposed);
        result.Tokens.ShouldBe(140);
        model.Requests.Single().JsonSchema.ShouldBe(AgentAnswerSchema.FormGlossJson);
        model.Requests.Single().PackageJson.ShouldContain("Verb Aorist Aktiv Indikativ 3. Person Singular");
        await glosses.Received(1).UpsertProposalAsync(
            Arg.Is<FormGlossProposal>(p => p.LemmaKey == "G3089 λύω" && p.Code == "V-AAI-3S" && p.Suffix == "" && p.Gloss == "er/sie/es löste" && p.AgentRunId == 9 && p.UserId == 4),
            Arg.Any<CancellationToken>());
        await glosses.Received(2).UpsertProposalAsync(Arg.Any<FormGlossProposal>(), Arg.Any<CancellationToken>());
        await runs.Received(1).AddRunUsageAsync(9, 100, 0, 40, Arg.Any<decimal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AMissingCode_IsAskedOnceMoreWithTheProblem_AndStoredWhenTheSecondAnswerHasIt()
    {
        var (glosser, glosses, _) = Create();
        var model = new StubModel(
            """{"glosses":[{"code":"V-AAI-3S","gloss":"er/sie/es löste"}]}""",
            """{"glosses":[{"code":"V-PAI-1P","gloss":"wir lösen"}]}""");

        var result = await glosser.GlossAsync(model, Profile, Prompt, Run, Luo, CancellationToken.None);

        result.Items.Count.ShouldBe(2);
        result.Items.ShouldAllBe(i => i.Proposed);
        model.Requests.Count.ShouldBe(2);
        model.Requests[1].PackageJson.ShouldContain(FormGlossValidator.Missing);
        model.Requests[1].PackageJson.ShouldNotContain("V-AAI-3S");
        await glosses.Received(2).UpsertProposalAsync(Arg.Any<FormGlossProposal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmptyMissingAndExtraAnswers_AreReportedAsRejected_AndNeverStored()
    {
        var (glosser, glosses, _) = Create();
        var model = new StubModel(
            """{"glosses":[{"code":"V-AAI-3S","gloss":" "},{"code":"V-FAI-3S","gloss":"er/sie/es wird lösen"}]}""",
            "not json");

        var result = await glosser.GlossAsync(model, Profile, Prompt, Run, Luo, CancellationToken.None);

        result.Items.ShouldAllBe(i => !i.Proposed);
        result.Items.Single(i => i.Code == "V-AAI-3S").Reason.ShouldBe(FormGlossValidator.Missing);
        result.Items.Single(i => i.Code == "V-PAI-1P").Reason.ShouldBe(FormGlossValidator.Missing);
        var extra = result.Items.Single(i => i.Code == "V-FAI-3S");
        extra.Extra.ShouldBeTrue();
        extra.Reason.ShouldBe(FormGlossValidator.Extra);
        model.Requests[1].PackageJson.ShouldContain(FormGlossValidator.Empty);
        await glosses.DidNotReceive().UpsertProposalAsync(Arg.Any<FormGlossProposal>(), Arg.Any<CancellationToken>());
    }
}
