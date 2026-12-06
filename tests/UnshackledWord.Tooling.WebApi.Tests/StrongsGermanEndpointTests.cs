using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.StrongsGerman;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman;
using Approve = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Approve;
using Edit = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Edit;
using Reject = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Reject;
using RunEstimate = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.RunEstimate;
using RunStart = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.RunStart;
using Translate = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Translate;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0036.2: request validators of the German Strong's text endpoints and their status mapping.</summary>
public class StrongsGermanEndpointTests
{
    private static StrongsGermanTranslateRequest Translation(string strongs = "H1254", string profile = "p", List<string>? kinds = null) =>
        new() { Strongs = strongs, Profile = profile, Kinds = kinds };

    [Theory]
    [InlineData("H1254", true)]
    [InlineData("h1254a", true)]
    [InlineData("G0094", true)]
    [InlineData("1254", false)]
    [InlineData("", false)]
    public void Translate_NeedsAStrongsNumber(string strongs, bool valid) =>
        new Translate.Validator().Validate(Translation(strongs)).IsValid.ShouldBe(valid);

    [Fact]
    public void Translate_NeedsAProfile_AndNeverTakesKjvDef()
    {
        var validator = new Translate.Validator();

        validator.Validate(Translation(profile: "")).IsValid.ShouldBeFalse();
        validator.Validate(Translation(kinds: ["lexicon", "strongsDef"])).IsValid.ShouldBeTrue();
        validator.Validate(Translation(kinds: ["kjvDef"])).IsValid.ShouldBeFalse();
        validator.Validate(Translation(kinds: [])).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Runs_LimitIsOneTo500_AndCapsMustBePositive()
    {
        var estimate = new RunEstimate.Validator();
        var start = new RunStart.Validator();

        estimate.Validate(new StrongsGermanRunRangeRequest { Profile = "p", Limit = 500 }).IsValid.ShouldBeTrue();
        estimate.Validate(new StrongsGermanRunRangeRequest { Profile = "p", Limit = 501 }).IsValid.ShouldBeFalse();
        estimate.Validate(new StrongsGermanRunRangeRequest { Profile = "p", Limit = 0 }).IsValid.ShouldBeFalse();
        estimate.Validate(new StrongsGermanRunRangeRequest { Profile = "p" }).IsValid.ShouldBeTrue();
        start.Validate(new StartStrongsGermanRunRequest { Profile = "p", MaxCostUsd = 0 }).IsValid.ShouldBeFalse();
        start.Validate(new StartStrongsGermanRunRequest { Profile = "p", MaxTokens = 1000, MaxCostUsd = 1 }).IsValid.ShouldBeTrue();
        start.Validate(new StartStrongsGermanRunRequest { Profile = "" }).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData("H1254A", "lexicon", true)]
    [InlineData("H1254", "lexicon", true)]
    [InlineData("H1254", "derivation", true)]
    [InlineData("H1254A", "derivation", false)]
    [InlineData("H1254", "kjvDef", true)]
    [InlineData("H1254", "other", false)]
    [InlineData("", "lexicon", false)]
    public void ReviewEndpoints_CheckKeyAndKind(string key, string kind, bool valid)
    {
        new Approve.Validator().Validate(new StrongsGermanTextKeyRequest { Key = key, Kind = kind }).IsValid.ShouldBe(valid);
        new Reject.Validator().Validate(new StrongsGermanTextKeyRequest { Key = key, Kind = kind }).IsValid.ShouldBe(valid);
        new Edit.Validator().Validate(new EditStrongsGermanTextRequest { Key = key, Kind = kind, Text = "Text" }).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void Edit_NeedsText()
    {
        var validator = new Edit.Validator();

        validator.Validate(new EditStrongsGermanTextRequest { Key = "H1254", Kind = "strongsDef", Text = "" }).IsValid.ShouldBeFalse();
        validator.Validate(new EditStrongsGermanTextRequest { Key = "H1254", Kind = "strongsDef", Text = new string('a', 20_001) }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void StatusOf_MapsOutcomes()
    {
        StrongsGermanHttp.StatusOf(StrongsGermanOutcome.BadRequest).ShouldBe(400);
        StrongsGermanHttp.StatusOf(StrongsGermanOutcome.NotFound).ShouldBe(404);
        StrongsGermanHttp.StatusOf(StrongsGermanOutcome.ProviderFailed).ShouldBe(502);
        StrongsGermanHttp.StatusOf(StrongsGermanReviewOutcome.NoProposal).ShouldBe(409);
        StrongsGermanHttp.StatusOf(StrongsGermanReviewOutcome.Invalid).ShouldBe(400);
    }
}
