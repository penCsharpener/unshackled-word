using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.List;

/// <summary>The review list of speaker suggestions (roadmap 0041.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListSpeakerProposalsRequest, SpeakerProposalReviewListResponse>
{
    private readonly SpeakerProposalService _service;

    public Endpoint(SpeakerProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("speakers/proposals");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Maintainer: speaker suggestions, pending first, with the speaker of every word before and after (`page`, `pageSize` 1..50).");
    }

    public override async Task HandleAsync(ListSpeakerProposalsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync(await _service.ListAsync(req.Page, req.PageSize, ct), ct);
    }
}

public sealed class Validator : Validator<ListSpeakerProposalsRequest>
{
    public Validator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, 100_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 50);
    }
}
