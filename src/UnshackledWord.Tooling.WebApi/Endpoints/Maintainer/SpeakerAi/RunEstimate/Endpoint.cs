using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.RunEstimate;

/// <summary>Dry run of a speaker-tag run (roadmap 0041.8b). Nothing is written, no model is called.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SpeakerRunRangeRequest, SpeakerRunEstimateResponse>
{
    private readonly SpeakerRunService _service;

    public Endpoint(SpeakerRunService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("speakers/ai/runs/estimate");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of a speaker-tag run: selection (gaps, uncertain, range, calibration), bibleBookId, for range fromChapter, fromVerse, "
                                 + "toChapter, toVerse (at most 300 verses), limit (passages, 1..2000), askAgain, profile, model. Returns passages, verses, words, "
                                 + "requests, tokens, cost, caps, the newest calibration and calibrationNeeded. 404 when nothing is left.");
    }

    public override async Task HandleAsync(SpeakerRunRangeRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var result = await _service.EstimateAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (result.Estimate is null)
        {
            AddError(result.Error ?? "Estimate failed.");
            await Send.ErrorsAsync(SpeakerAiHttp.StatusOf(result.Outcome), ct);
            return;
        }

        await Send.OkAsync(result.Estimate, ct);
    }
}

public sealed class Validator : Validator<SpeakerRunRangeRequest>
{
    public Validator()
    {
        Include(new SpeakerRunRangeValidator());
    }
}
