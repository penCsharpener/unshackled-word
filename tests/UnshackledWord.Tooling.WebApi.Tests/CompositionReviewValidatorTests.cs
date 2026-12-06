using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview;
using Confirm = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.Confirm;
using GetEntry = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.GetEntry;
using ListProposals = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.ListProposals;
using PutEntry = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.PutEntry;
using Reject = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.Reject;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0034.13: the request validators of the composition review and editor endpoints, and the status mapping.</summary>
public class CompositionReviewValidatorTests
{
    private static CompositionPartInput Part(string kind = "stem", string? key = "G1342", string? form = null) => new() { Kind = kind, Key = key, Form = form };

    private static PutCompositionEntryRequest Put(string outcome = "links", params CompositionPartInput[] parts) =>
        new() { Strongs = "G0094", Outcome = outcome, Parts = parts.Length == 0 && outcome == "links" ? [Part()] : [.. parts] };

    [Theory]
    [InlineData("G0094", true)]
    [InlineData("H1254A", true)]
    [InlineData("G20194", true)]
    [InlineData("g0094", false)]
    [InlineData("G94", false)]
    [InlineData("", false)]
    public void Get_NeedsAStrongsKey(string key, bool valid) =>
        new GetEntry.Validator().Validate(new GetCompositionEntryRequest { Strongs = key }).IsValid.ShouldBe(valid);

    [Fact]
    public void Put_AcceptsALinksSetAndAnEmptyOtherOutcome()
    {
        var validator = new PutEntry.Validator();

        validator.Validate(Put(parts: [Part("prefix", null, "ἀ-"), Part()])).IsValid.ShouldBeTrue();
        validator.Validate(Put("primitive")).IsValid.ShouldBeTrue();
        validator.Validate(Put("unknown")).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Put_RefusesBrokenShapes()
    {
        var validator = new PutEntry.Validator();

        validator.Validate(Put("maybe")).IsValid.ShouldBeFalse();
        validator.Validate(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "links", Parts = [] }).IsValid.ShouldBeFalse();
        validator.Validate(Put("primitive", Part())).IsValid.ShouldBeFalse();
        validator.Validate(Put(parts: Part("nonsense"))).IsValid.ShouldBeFalse();
        validator.Validate(Put(parts: Part(key: null))).IsValid.ShouldBeFalse();
        validator.Validate(Put(parts: Part(key: "G1342", form: "ἀ-"))).IsValid.ShouldBeFalse();
        validator.Validate(Put(parts: Part(key: "x1"))).IsValid.ShouldBeFalse();
        validator.Validate(Put(parts: Enumerable.Range(0, CompositionReviewService.MaxParts + 1).Select(_ => Part()).ToArray())).IsValid.ShouldBeFalse();
        validator.Validate(new PutCompositionEntryRequest { Strongs = "G0094", Outcome = "primitive", Note = new string('x', 301) }).IsValid.ShouldBeFalse();
        validator.Validate(new PutCompositionEntryRequest { Strongs = "bad", Outcome = "primitive" }).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(null, null, null, 1, 50, true)]
    [InlineData("greek", 3, "high", 2, 200, true)]
    [InlineData("klingon", null, null, 1, 50, false)]
    [InlineData(null, 0, null, 1, 50, false)]
    [InlineData(null, null, "low", 1, 50, false)]
    [InlineData(null, null, null, 0, 50, false)]
    [InlineData(null, null, null, 1, 201, false)]
    public void List_ValidatesTheFilters(string? lang, int? runId, string? confidence, int page, int pageSize, bool valid) =>
        new ListProposals.Validator().Validate(new ListCompositionProposalsRequest { Lang = lang, RunId = runId, Confidence = confidence, Page = page, PageSize = pageSize }).IsValid.ShouldBe(valid);

    [Fact]
    public void Confirm_NeedsKeysOrARunWithHigh_NotBoth_AndReplaceHumanOnlyForOneKey()
    {
        var validator = new Confirm.Validator();

        validator.Validate(new ConfirmCompositionProposalsRequest { Keys = ["G0094", "H1254A"] }).IsValid.ShouldBeTrue();
        validator.Validate(new ConfirmCompositionProposalsRequest { RunId = 4, Confidence = "high" }).IsValid.ShouldBeTrue();
        validator.Validate(new ConfirmCompositionProposalsRequest { Keys = ["G0094"], ReplaceHuman = true }).IsValid.ShouldBeTrue();

        validator.Validate(new ConfirmCompositionProposalsRequest()).IsValid.ShouldBeFalse();
        validator.Validate(new ConfirmCompositionProposalsRequest { RunId = 4 }).IsValid.ShouldBeFalse();
        validator.Validate(new ConfirmCompositionProposalsRequest { RunId = 4, Confidence = "high", Keys = ["G0094"] }).IsValid.ShouldBeFalse();
        validator.Validate(new ConfirmCompositionProposalsRequest { Keys = ["nope"] }).IsValid.ShouldBeFalse();
        validator.Validate(new ConfirmCompositionProposalsRequest { Keys = ["G0094", "G0095"], ReplaceHuman = true }).IsValid.ShouldBeFalse();
        validator.Validate(new ConfirmCompositionProposalsRequest { RunId = 4, Confidence = "high", ReplaceHuman = true }).IsValid.ShouldBeFalse();
        validator.Validate(new ConfirmCompositionProposalsRequest { Keys = Enumerable.Range(1, CompositionReviewService.MaxKeys + 1).Select(i => $"G{i:D4}").ToList() }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Reject_NeedsOneToMaxKeys()
    {
        var validator = new Reject.Validator();

        validator.Validate(new RejectCompositionProposalsRequest { Keys = ["G0094"] }).IsValid.ShouldBeTrue();
        validator.Validate(new RejectCompositionProposalsRequest { Keys = [] }).IsValid.ShouldBeFalse();
        validator.Validate(new RejectCompositionProposalsRequest { Keys = ["x"] }).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(CompositionReviewOutcome.NotFound, 404)]
    [InlineData(CompositionReviewOutcome.NoProposal, 409)]
    [InlineData(CompositionReviewOutcome.HumanProtected, 409)]
    [InlineData(CompositionReviewOutcome.Cycle, 400)]
    [InlineData(CompositionReviewOutcome.Invalid, 400)]
    public void Status_MapsTheOutcome(CompositionReviewOutcome outcome, int status) =>
        CompositionReviewHttp.StatusOf(outcome).ShouldBe(status);
}
