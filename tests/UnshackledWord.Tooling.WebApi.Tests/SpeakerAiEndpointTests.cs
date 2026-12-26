using FastEndpoints;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi;
using EstimateValidator = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.RunEstimate.Validator;
using ReportEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.RunReport.Endpoint;
using StartValidator = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.RunStart.Validator;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0041.8b: roles, validators and status codes of the <c>speaker-tag</c> endpoints.</summary>
public class SpeakerAiEndpointTests
{
    private static readonly Type[] Endpoints =
    [
        typeof(Endpoints.Maintainer.SpeakerAi.RunEstimate.Endpoint), typeof(Endpoints.Maintainer.SpeakerAi.RunStart.Endpoint), typeof(ReportEndpoint),
    ];

    [Fact]
    public void Every_endpoint_requires_a_login()
    {
        Endpoints.ShouldAllBe(t => t.GetCustomAttributes(true).Any(a => a.GetType().Name == "RequiresLoginAttribute"));
    }

    [Fact]
    public void Only_admins_and_maintainers_may_call_them()
    {
        var report = Factory.Create<ReportEndpoint>(new object[] { null! });

        report.Definition.AllowedRoles!.Order().ShouldBe(["admin", "maintainer"]);
    }

    [Theory]
    [InlineData("gaps", null, null, true)]
    [InlineData("everything", null, null, false)]
    [InlineData("gaps", 67, null, false)]
    [InlineData("gaps", null, 2001, false)]
    [InlineData("range", null, null, false)]
    public void The_validators_check_selection_book_range_and_limit(string selection, int? book, int? limit, bool valid)
    {
        var request = new StartSpeakerRunRequest { Selection = selection, BibleBookId = book, Limit = limit, Profile = "p" };

        new EstimateValidator().Validate(request).IsValid.ShouldBe(valid);
        new StartValidator().Validate(request).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void A_range_lies_in_one_book_and_does_not_end_before_it_starts_and_caps_are_positive()
    {
        var request = new StartSpeakerRunRequest
        {
            Selection = "range", BibleBookId = 43, FromChapter = 8, FromVerse = 1, ToChapter = 8, ToVerse = 59, Profile = "p",
        };
        new StartValidator().Validate(request).IsValid.ShouldBeTrue();

        request.ToChapter = 7;
        new StartValidator().Validate(request).IsValid.ShouldBeFalse();
        request.ToChapter = 8;
        request.MaxTokens = 0;
        new StartValidator().Validate(request).IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(global::UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunOutcomeKind.BadRequest, 400)]
    [InlineData(global::UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunOutcomeKind.NotFound, 404)]
    [InlineData(global::UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunOutcomeKind.Conflict, 409)]
    public void Outcomes_map_to_status_codes(global::UnshackledWord.Infrastructure.Speakers.AiRun.SpeakerRunOutcomeKind outcome, int status) =>
        SpeakerAiHttp.StatusOf(outcome).ShouldBe(status);
}
