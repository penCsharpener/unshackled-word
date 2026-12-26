using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Speakers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.Accept;

/// <summary>Maintainer accepts a speaker suggestion (roadmap 0041.7): written as a direct write, logged in the admin log.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<AcceptSpeakerProposalRequest, SpeakerProposalResponse>
{
    private readonly SpeakerProposalService _service;

    public Endpoint(SpeakerProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("speakers/proposals/{id}/accept");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<SpeakerProposalResponse>(200).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409));
    }

    public override async Task HandleAsync(AcceptSpeakerProposalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var outcome = await _service.AcceptAsync(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), req.Id, ct);
        if (outcome.Status == SpeakerProposalStatus.Ok)
        {
            await Send.OkAsync(outcome.Proposal!, ct);
            return;
        }

        AddError(outcome.Message!);
        await Send.ErrorsAsync(SpeakerTagHttp.StatusCode(outcome.Status), ct);
    }
}

public sealed class Validator : Validator<AcceptSpeakerProposalRequest>
{
    public Validator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
