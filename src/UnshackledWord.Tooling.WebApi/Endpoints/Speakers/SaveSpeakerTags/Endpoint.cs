using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.SaveSpeakerTags;

/// <summary>Maintainer sets the speaker of a range of original words (roadmap 0041.6). Suggestions of other users come with 0041.7; until then 403.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SaveSpeakerTagsRequest, object>
{
    private readonly SpeakerTagService _service;

    public Endpoint(SpeakerTagService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("tags");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<GetSpeakerChapterResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409));
        Summary(s =>
        {
            s.Summary = "Admin/Maintainer: sets the speaker (`speakerId`) or `narrator` for the original words `from`..`to` of one chapter and answers with the chapter. "
                        + "`?dryRun=true` writes nothing. 409 when `tagVersion` is not that of the chapter answer any more.";
        });
    }

    public override async Task HandleAsync(SaveSpeakerTagsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        if (!User.HasWriteRole())
        {
            await Send.ForbiddenAsync(ct);
            return;
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var outcome = await _service.SaveAsync(userId, req, ct);
        if (outcome.Status == SpeakerTagStatus.Ok)
        {
            await Send.OkAsync(outcome.Chapter!, ct);
            return;
        }

        AddError(outcome.Message!);
        await Send.ErrorsAsync(SpeakerTagHttp.StatusCode(outcome.Status), ct);
    }
}

public sealed class Validator : Validator<SaveSpeakerTagsRequest>
{
    public Validator()
    {
        Include(new SpeakerTagRangeValidator());
        RuleFor(x => x.SpeakerId)
            .Must((req, speaker) => req.Narrator != speaker.HasValue)
            .WithMessage("Give either speakerId or narrator.");
    }
}
