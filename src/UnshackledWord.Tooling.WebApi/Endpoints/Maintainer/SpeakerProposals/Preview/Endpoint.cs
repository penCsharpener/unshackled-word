using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Speakers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.Preview;

/// <summary>The chapter as it is and as it would be with a pending speaker suggestion (roadmap 0041.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SpeakerProposalRequest, SpeakerProposalPreviewResponse>
{
    private readonly SpeakerProposalService _service;

    public Endpoint(SpeakerProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("speakers/proposals/{id}/preview");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<SpeakerProposalPreviewResponse>(200).ProducesProblem(400).ProducesProblem(404));
    }

    public override async Task HandleAsync(SpeakerProposalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var outcome = await _service.PreviewAsync(req.Id, req.Level, ct);
        if (outcome.Status == SpeakerProposalStatus.Ok)
        {
            await Send.OkAsync(outcome.Preview!, ct);
            return;
        }

        AddError(outcome.Message!);
        await Send.ErrorsAsync(SpeakerTagHttp.StatusCode(outcome.Status), ct);
    }
}

public sealed class Validator : Validator<SpeakerProposalRequest>
{
    public Validator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Level).InclusiveBetween(0, 1000);
    }
}
