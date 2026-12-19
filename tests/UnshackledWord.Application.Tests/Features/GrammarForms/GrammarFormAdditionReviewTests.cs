using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

/// <summary>Roadmap 0037.10: review rules of added forms (an attested proposal can only be rejected), the maintainer view of proposals and the review service.</summary>
public class GrammarFormAdditionReviewTests
{
    private static readonly LemmaGroupInfo Luo =
        new(7, "grc", "G3089 λύω", "G3089", "λύω", "λυω", "", "", null, MorphologyKey.Verb, ["G3089"], 10, 0, 0, 0);

    private static GrammarFormAddition Addition(int id, string code, string form, string status, string origin = GrammarFormAdditionOrigin.Ai) =>
        new(id, Luo.LemmaKey, "G3089", code, "", form, form, "", null, default, default, status, origin);

    private static LemmaFormInfo Attested(string code, string form) =>
        new(ParadigmGroup.Finite, code, "G3089", LemmaFormCorpus.Nt, LemmaFormStatus.Confirmed, null, null, null, null, null, null, null, null, null, null, null, null, form,
            form, [form], 3);

    [Theory]
    [InlineData(GrammarFormAdditionStatus.Proposed, GrammarFormAdditionReviewAction.Confirm, 0, true)]
    [InlineData(GrammarFormAdditionStatus.Proposed, GrammarFormAdditionReviewAction.Confirm, 2, false)]
    [InlineData(GrammarFormAdditionStatus.Proposed, GrammarFormAdditionReviewAction.Edit, 2, false)]
    [InlineData(GrammarFormAdditionStatus.Proposed, GrammarFormAdditionReviewAction.Reject, 2, true)]
    [InlineData(GrammarFormAdditionStatus.Rejected, GrammarFormAdditionReviewAction.Confirm, 1, false)]
    [InlineData(GrammarFormAdditionStatus.Rejected, GrammarFormAdditionReviewAction.Confirm, 0, true)]
    [InlineData(GrammarFormAdditionStatus.Confirmed, GrammarFormAdditionReviewAction.Confirm, 1, true)]
    [InlineData(GrammarFormAdditionStatus.Confirmed, GrammarFormAdditionReviewAction.Reject, 0, true)]
    public void ReviewRefusal_OnlyRejectForAnAttestedProposal(string status, GrammarFormAdditionReviewAction action, int attested, bool allowed)
    {
        var refusal = GrammarFormAdditionRules.ReviewRefusal(Addition(1, "V-PAI-3S", "λύει", status), action, attested);

        (refusal is null).ShouldBe(allowed);
        if (!allowed)
        {
            refusal.ShouldStartWith("belegt (");
        }
    }

    [Fact]
    public void ProposedFormInfos_ShowOnlyOpenUnattestedProposals()
    {
        var additions = new[]
        {
            Addition(1, "V-PAI-1P", "λύομεν", GrammarFormAdditionStatus.Proposed),
            Addition(2, "V-PAI-2S", "λύεις", GrammarFormAdditionStatus.Rejected),
            Addition(3, "V-PAI-1S", "λύω", GrammarFormAdditionStatus.Confirmed, GrammarFormAdditionOrigin.Human),
            Addition(4, "V-PAI-3S", "λύει", GrammarFormAdditionStatus.Proposed),
            Addition(5, "X-NOPE", "λύε", GrammarFormAdditionStatus.Proposed),
        };

        var rows = GrammarFormAdditionRules.ProposedFormInfos(additions, Luo.Language, [Attested("V-PAI-3S", "λύει")]);

        var row = rows.ShouldHaveSingleItem();
        row.Form.ShouldBe("λύομεν");
        row.Corpus.ShouldBe(LemmaFormCorpus.Added);
        row.Status.ShouldBe(LemmaFormStatus.Proposed);
        row.ParadigmGroup.ShouldBe(ParadigmGroup.Finite);
        row.Person.ShouldBe(MorphologyKey.First);
        row.Number.ShouldBe(MorphologyKey.Plural);
        row.Occurrences.ShouldBe(0);
    }

    private static (GrammarFormAdditionService Service, IGrammarFormAdditionRepository Repository) Service(GrammarFormAddition stored)
    {
        var repository = Substitute.For<IGrammarFormAdditionRepository>();
        var groups = Substitute.For<ILemmaFormsReadRepository>();
        groups.FindGroupAsync(Luo.LemmaKey, Arg.Any<CancellationToken>()).Returns(Luo);
        repository.GetAsync(stored.Id, Arg.Any<CancellationToken>()).Returns(stored);
        repository.SetStatusAsync(stored, Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(ci => stored with { Status = ci.ArgAt<string>(1) });
        repository.UpdateAsync(stored, Arg.Any<GrammarFormAdditionCandidate>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(ci => stored with { Form = ci.ArgAt<GrammarFormAdditionCandidate>(1).Form, Status = GrammarFormAdditionStatus.Confirmed, Origin = GrammarFormAdditionOrigin.Human });

        return (new GrammarFormAdditionService(repository, groups), repository);
    }

    [Fact]
    public async Task Confirm_OfAnAttestedProposal_IsRefused_RejectIsNot()
    {
        var proposal = Addition(9, "V-PAI-3S", "λύει", GrammarFormAdditionStatus.Proposed);
        var (service, repository) = Service(proposal);
        repository.CountAttestedAsync(Luo.Id, "V-PAI-3S", "", "λύει", Arg.Any<CancellationToken>()).Returns(4);
        var token = TestContext.Current.CancellationToken;

        var confirm = await service.ReviewAsync(9, GrammarFormAdditionReviewAction.Confirm, null, null, null, null, null, 1, token);
        confirm.Outcome.ShouldBe(GrammarFormAdditionOutcome.Attested);
        confirm.Occurrences.ShouldBe(4);
        await repository.DidNotReceiveWithAnyArgs().SetStatusAsync(default!, default!, default, default);

        var reject = await service.ReviewAsync(9, GrammarFormAdditionReviewAction.Reject, null, null, null, null, null, 1, token);
        reject.Outcome.ShouldBe(GrammarFormAdditionOutcome.Saved);
        reject.Addition!.Status.ShouldBe(GrammarFormAdditionStatus.Rejected);
    }

    [Fact]
    public async Task Confirm_And_Edit_OfAnOpenProposal()
    {
        var proposal = Addition(9, "V-PAI-1P", "λύομεν", GrammarFormAdditionStatus.Proposed);
        var (service, repository) = Service(proposal);
        var token = TestContext.Current.CancellationToken;

        var confirm = await service.ReviewAsync(9, GrammarFormAdditionReviewAction.Confirm, null, null, null, null, null, 1, token);
        confirm.Outcome.ShouldBe(GrammarFormAdditionOutcome.Saved);
        await repository.Received(1).SetStatusAsync(proposal, GrammarFormAdditionStatus.Confirmed, 1, Arg.Any<CancellationToken>());

        // edit keeps the stored values it is not given and goes through the addition rules
        var edit = await service.ReviewAsync(9, GrammarFormAdditionReviewAction.Edit, null, null, null, "λυομεν", null, 1, token);
        edit.Outcome.ShouldBe(GrammarFormAdditionOutcome.Saved);
        edit.Addition!.Origin.ShouldBe(GrammarFormAdditionOrigin.Human);
        await repository.Received(1).UpdateAsync(proposal, Arg.Is<GrammarFormAdditionCandidate>(c => c.Code == "V-PAI-1P" && c.Form == "λυομεν"), "", 1, null,
            Arg.Any<CancellationToken>());

        var bad = await service.ReviewAsync(9, GrammarFormAdditionReviewAction.Edit, null, "N-NSM", null, null, null, 1, token);
        bad.Outcome.ShouldBe(GrammarFormAdditionOutcome.Invalid);
    }

    [Fact]
    public async Task MaintainerAdd_OfAPendingProposal_ConfirmsThatRow()
    {
        var rejected = Addition(9, "V-PAI-1P", "λύομεν", GrammarFormAdditionStatus.Rejected);
        var (service, repository) = Service(rejected);
        repository.FindDuplicateAsync(Luo.LemmaKey, "V-PAI-1P", "", "λύομεν", null, Arg.Any<CancellationToken>()).Returns(rejected);

        var result = await service.AddAsync(Luo.LemmaKey, null, "V-PAI-1P", null, "λύομεν", "Grammatik", 3, "wir lösen", TestContext.Current.CancellationToken);

        result.Outcome.ShouldBe(GrammarFormAdditionOutcome.Saved);
        await repository.Received(1).UpdateAsync(rejected, Arg.Any<GrammarFormAdditionCandidate>(), "Grammatik", 3, "wir lösen", Arg.Any<CancellationToken>());
        await repository.DidNotReceiveWithAnyArgs().InsertAsync(default!, default!, default!, default, default);
    }

    [Fact]
    public async Task UnknownId_IsNotFound()
    {
        var (service, _) = Service(Addition(9, "V-PAI-1P", "λύομεν", GrammarFormAdditionStatus.Proposed));

        (await service.ReviewAsync(42, GrammarFormAdditionReviewAction.Confirm, null, null, null, null, null, 1, TestContext.Current.CancellationToken)).Outcome
            .ShouldBe(GrammarFormAdditionOutcome.NotFound);
    }
}
