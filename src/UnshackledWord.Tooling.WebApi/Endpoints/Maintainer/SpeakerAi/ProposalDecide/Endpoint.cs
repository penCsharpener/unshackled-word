using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.ProposalDecide;

/// <summary>Accept, change or reject AI proposals for speakers (roadmap 0041.8c).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<DecideSpeakerRunProposalsRequest, DecideSpeakerRunProposalsResponse>
{
    private readonly SpeakerReviewService _service;

    public Endpoint(SpeakerReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("speakers/ai/proposals/decide");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Maintainer: `action` accept, change (one id, `speakerId` or `narrator`) or reject for 1..50 `ids`. Each id is decided on "
                                 + "its own; `results[].status` is ok, stale, notPending or notFound. 400 for bad input or an unknown speaker.");
    }

    public override async Task HandleAsync(DecideSpeakerRunProposalsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";

        if (await _service.DecideAsync(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), req, ct) is not { } response)
        {
            AddError(SpeakerReviewService.UnknownSpeaker);
            await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);
            return;
        }

        await Send.OkAsync(response, ct);
    }
}

public sealed class Validator : Validator<DecideSpeakerRunProposalsRequest>
{
    public const int MaxIds = 50;

    public Validator()
    {
        RuleFor(x => x.Ids).NotNull();
        RuleFor(x => x.Ids)
            .Must(ids => ids.Count is >= 1 and <= MaxIds && ids.Distinct().Count() == ids.Count && ids.All(id => id > 0))
            .WithMessage($"ids must be 1 to {MaxIds} distinct ids.")
            .When(x => x.Ids is not null);
        RuleFor(x => x.Action)
            .Must(a => a is SpeakerReviewService.Accept or SpeakerReviewService.Change or SpeakerReviewService.Reject)
            .WithMessage("action must be accept, change or reject.");
        When(x => x.Action == SpeakerReviewService.Change, () =>
        {
            RuleFor(x => x.Ids).Must(ids => ids.Count == 1).WithMessage("change takes exactly one id.").When(x => x.Ids is not null);
            RuleFor(x => x).Must(x => x.Narrator != x.SpeakerId is not null).WithName("speakerId").WithMessage("change needs speakerId or narrator.");
        }).Otherwise(() =>
            RuleFor(x => x).Must(x => !x.Narrator && x.SpeakerId is null).WithName("speakerId").WithMessage("speakerId and narrator belong to change."));
    }
}
