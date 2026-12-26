using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Speakers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.Reject;

/// <summary>Maintainer rejects a speaker suggestion with a reason the author sees (roadmap 0041.7); logged in the admin log.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<RejectSpeakerProposalRequest, SpeakerProposalResponse>
{
    private readonly SpeakerProposalService _service;

    public Endpoint(SpeakerProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("speakers/proposals/{id}/reject");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Maintainer: rejects a pending suggestion, `{ \"reason\": \"…\" }` required (max 500 characters).");
    }

    public override async Task HandleAsync(RejectSpeakerProposalRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var outcome = await _service.RejectAsync(actorId, req.Id, req.Reason!, ct);
        if (outcome.Status == SpeakerProposalStatus.Ok)
        {
            await Send.OkAsync(outcome.Proposal!, ct);
            return;
        }

        AddError(outcome.Message!);
        await Send.ErrorsAsync(SpeakerTagHttp.StatusCode(outcome.Status), ct);
    }
}

public sealed class Validator : Validator<RejectSpeakerProposalRequest>
{
    public const int MaxReasonLength = 500;

    public Validator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Reason)
            .Must(reason => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxReasonLength)
            .WithMessage($"reason is required and has at most {MaxReasonLength} characters.");
    }
}
