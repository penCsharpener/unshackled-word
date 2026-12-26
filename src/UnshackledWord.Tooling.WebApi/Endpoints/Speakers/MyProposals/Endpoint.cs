using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.MyProposals;

/// <summary>The caller's own speaker suggestions (roadmap 0041.7), all states, so the editor can show a rejection reason.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<MySpeakerProposalsRequest, MySpeakerProposalsResponse>
{
    private readonly SpeakerProposalService _service;

    public Endpoint(SpeakerProposalService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("proposals/mine");
        Group<RouteGroupConfig>();
        Summary(s => s.Summary = "Logged-in user: own speaker suggestions, newest first (at most 200), of one chapter (`bibleBookId`, `chapter`) or all.");
    }

    public override async Task HandleAsync(MySpeakerProposalsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await Send.OkAsync(await _service.ListMineAsync(userId, req.BibleBookId, req.Chapter, ct), ct);
    }
}

public sealed class Validator : Validator<MySpeakerProposalsRequest>
{
    public Validator()
    {
        RuleFor(x => x.BibleBookId).InclusiveBetween(1, 66);
        RuleFor(x => x.Chapter).InclusiveBetween(1, 150);
        RuleFor(x => x.Chapter).Must((req, chapter) => chapter.HasValue == req.BibleBookId.HasValue).WithMessage("Give bibleBookId and chapter, or neither.");
    }
}
