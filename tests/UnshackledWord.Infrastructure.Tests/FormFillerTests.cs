using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.FormFill;
using UnshackledWord.Infrastructure.GrammarForms.FormFill;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0037.11 with a stub model: accepted forms become AI proposals, null answers are reported, rejected slots are asked once more, nothing else is stored.</summary>
public class FormFillerTests
{
    private static readonly AgentProfile Profile = new() { Name = "stub", Kind = AgentProviderKinds.Ollama, BaseUrl = "http://localhost:11434", Model = "m1" };
    private static readonly AgentPrompt Prompt = new("form-fill-v1", "form-fill", "PREFIX");
    private static readonly AgentRunRecord Run = new() { Id = 9, AiUserId = 4, Model = "m1" };
    private static readonly LemmaGroupInfo Luo = new(1, "grc", "G3089 λύω", "G3089", "λύω", "λυω", "lyo", "to loose", "lösen", "verb", ["G3089"], 40, 0, 0, 0);

    private static readonly FormFillGroupPlan Plan = new(Luo, [], [],
    [
        new FormFillSlot("V-PAI-1P", "Verb Präsens Aktiv Indikativ 1. Person Plural", "finite.indicative.active", "first.plural", "present"),
        new FormFillSlot("V-PAI-2P", "Verb Präsens Aktiv Indikativ 2. Person Plural", "finite.indicative.active", "second.plural", "present"),
        new FormFillSlot("V-PAI-3P", "Verb Präsens Aktiv Indikativ 3. Person Plural", "finite.indicative.active", "third.plural", "present"),
    ], new HashSet<(string, string)>(), new HashSet<(string, string)>());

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

    private static (FormFiller Filler, IFormFillRepository Repository) Create()
    {
        var repository = Substitute.For<IFormFillRepository>();
        repository.AddProposalAsync(default!, default!, default, default, default).ReturnsForAnyArgs(true);

        return (new FormFiller(repository, Substitute.For<IAgentRunRepository>(), NullLogger<FormFiller>.Instance), repository);
    }

    [Fact]
    public async Task AcceptedForms_AreStoredAsProposals_NullIsReported_AndNothingElseIsStored()
    {
        var (filler, repository) = Create();
        var model = new StubModel("""{"slots":[{"code":"V-PAI-1P","form":"λύομεν"},{"code":"V-PAI-2P","form":null},{"code":"V-PAI-3P","form":"λύουσιν"}]}""");

        var result = await filler.FillAsync(model, Profile, Prompt, Run, Plan, CancellationToken.None);

        result.Items.Where(i => i.IsProposed).Select(i => (i.Code, i.Form)).ShouldBe([("V-PAI-1P", "λύομεν"), ("V-PAI-3P", "λύουσιν")]);
        result.Items.Single(i => i.Kind == FormFillItemKind.Null).Code.ShouldBe("V-PAI-2P");
        model.Requests.Count.ShouldBe(1);
        model.Requests[0].JsonSchema.ShouldBe(AgentAnswerSchema.FormFillJson);
        await repository.Received(2).AddProposalAsync("G3089 λύω", Arg.Any<GrammarFormAdditionCandidate>(), 9, 4, Arg.Any<CancellationToken>());
        await repository.Received(1).AddProposalAsync("G3089 λύω", Arg.Is<GrammarFormAdditionCandidate>(c => c.Code == "V-PAI-1P" && c.Form == "λύομεν"), 9, 4, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARejectedSlot_IsAskedOnceMoreWithTheProblem_AndReportedWhenStillWrong()
    {
        var (filler, repository) = Create();
        var model = new StubModel(
            """{"slots":[{"code":"V-PAI-1P","form":"lyomen"},{"code":"V-PAI-2P","form":"λύετε"},{"code":"V-PAI-3P","form":null},{"code":"V-XXX","form":"α"}]}""",
            """{"slots":[{"code":"V-PAI-1P","form":"lyomen"}]}""");

        var result = await filler.FillAsync(model, Profile, Prompt, Run, Plan, CancellationToken.None);

        model.Requests.Count.ShouldBe(2);
        model.Requests[1].PackageJson.ShouldContain("griechische Buchstaben");
        model.Requests[1].PackageJson.ShouldNotContain("V-PAI-2P");
        var rejected = result.Items.Single(i => i.Kind == FormFillItemKind.Rejected);
        (rejected.Code, rejected.Form).ShouldBe(("V-PAI-1P", "lyomen"));
        result.Items.Single(i => i.Kind == FormFillItemKind.Extra).Code.ShouldBe("V-XXX");
        result.Items.Single(i => i.Kind == FormFillItemKind.Null).Code.ShouldBe("V-PAI-3P");
        result.Items.Single(i => i.IsProposed).Code.ShouldBe("V-PAI-2P");
        await repository.Received(1).AddProposalAsync(Arg.Any<string>(), Arg.Any<GrammarFormAdditionCandidate>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ABrokenAnswer_RejectsEverySlot_AfterTheRetry()
    {
        var (filler, repository) = Create();
        var model = new StubModel("not json", "still not json");

        var result = await filler.FillAsync(model, Profile, Prompt, Run, Plan, CancellationToken.None);

        result.Items.ShouldAllBe(i => i.Kind == FormFillItemKind.Rejected && i.Reason == FormFillValidator.Missing);
        result.Items.Count.ShouldBe(3);
        await repository.DidNotReceiveWithAnyArgs().AddProposalAsync(default!, default!, default, default, default);
    }

    [Fact]
    public async Task AFormStoredInTheMeantime_IsReportedAsDuplicate()
    {
        var (filler, repository) = Create();
        repository.AddProposalAsync(default!, default!, default, default, default).ReturnsForAnyArgs(false);
        var model = new StubModel("""{"slots":[{"code":"V-PAI-1P","form":"λύομεν"},{"code":"V-PAI-2P","form":null},{"code":"V-PAI-3P","form":null}]}""");

        var result = await filler.FillAsync(model, Profile, Prompt, Run, Plan, CancellationToken.None);

        result.Items.Single(i => i.Code == "V-PAI-1P").Reason.ShouldBe(FormFillValidator.Duplicate);
    }
}
