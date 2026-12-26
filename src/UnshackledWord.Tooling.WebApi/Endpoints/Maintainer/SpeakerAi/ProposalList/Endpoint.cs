using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.ProposalList;

/// <summary>The review list of the items of speaker-tag runs (roadmap 0041.8c).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListSpeakerRunProposalsRequest, SpeakerRunProposalListResponse>
{
    private readonly SpeakerReviewService _service;

    public Endpoint(SpeakerReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("speakers/ai/proposals");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Maintainer: AI proposals for speakers. `state` pending (default), decided (newest first) or unknown (no answer, no tag "
                                 + "yet); optional `bibleBookId`, `runId`, `confidence`; `page`, `pageSize` 1..50.");
    }

    public override async Task HandleAsync(ListSpeakerRunProposalsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync(await _service.ListAsync(req, ct), ct);
    }
}

public sealed class Validator : Validator<ListSpeakerRunProposalsRequest>
{
    public Validator()
    {
        RuleFor(x => x.State).Must(s => s is "pending" or "decided" or "unknown").WithMessage("state must be pending, decided or unknown.");
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66).When(x => x.BibleBookId is not null);
        RuleFor(x => x.RunId).GreaterThan(0).When(x => x.RunId is not null);
        RuleFor(x => x.Confidence).Must(c => c is null or "high" or "low").WithMessage("confidence must be high or low.");
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}
