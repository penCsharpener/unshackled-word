using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.ResetSpeakerTags;

/// <summary>Maintainer removes the own tags of a range, so the source shows again (roadmap 0041.6).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ResetSpeakerTagsRequest, object>
{
    private readonly SpeakerTagService _service;

    public Endpoint(SpeakerTagService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("tags");
        Group<RouteGroupConfig>();
        Description(b => b.Accepts<ResetSpeakerTagsRequest>("application/json")
            .Produces<GetSpeakerChapterResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409));
        Summary(s => s.Summary = "Admin/Maintainer: removes the own speaker tags of the original words `from`..`to` of one chapter and answers with the chapter.");
    }

    public override async Task HandleAsync(ResetSpeakerTagsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        if (!User.HasWriteRole())
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var outcome = await _service.ResetAsync(userId, req, ct);
        if (outcome.Status == SpeakerTagStatus.Ok)
        {
            await Send.OkAsync(outcome.Chapter!, ct);
            return;
        }

        AddError(outcome.Message!);
        await Send.ErrorsAsync(SpeakerTagHttp.StatusCode(outcome.Status), ct);
    }
}

public sealed class Validator : Validator<ResetSpeakerTagsRequest>
{
    public Validator()
    {
        Include(new SpeakerTagRangeValidator());
    }
}
