using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.SaveSpeakerTags;

/// <summary>Maintainer sets the speaker of a range of original words (roadmap 0041.6); any other user suggests it (roadmap 0041.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SaveSpeakerTagsRequest, object>
{
    private readonly SpeakerTagService _service;

    private readonly SpeakerProposalService _proposals;

    public Endpoint(SpeakerTagService service, SpeakerProposalService proposals)
    {
        _service = service;
        _proposals = proposals;
    }

    public override void Configure()
    {
        Put("tags");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<GetSpeakerChapterResponse>(200).Produces<SpeakerProposalCreatedResponse>(202).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409));
        Summary(s =>
        {
            s.Summary = "Logged-in user. Admin/Maintainer: sets the speaker (`speakerId`) or `narrator` for the original words `from`..`to` of one chapter and answers with the chapter. "
                        + "`?dryRun=true` writes nothing. 409 when `tagVersion` is not that of the chapter answer any more.";
            s[202] = "Caller without Admin/Maintainer: stored as a pending suggestion, nothing shown to others (roadmap 0041.7).";
            s[200] = "The chapter; for another user the preview (`dryRun`), or nothing would change and the own pending suggestion of the range was withdrawn.";
        });
    }

    public override async Task HandleAsync(SaveSpeakerTagsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (!User.HasWriteRole() && !req.DryRun)
        {
            var suggestion = await _proposals.SuggestSaveAsync(userId, req, ct);
            if (suggestion.Status == SpeakerProposalStatus.Proposed)
            {
                await Send.ResponseAsync(new SpeakerProposalCreatedResponse { Proposal = suggestion.Proposal! }, StatusCodes.Status202Accepted, ct);
            }
            else if (suggestion.Status == SpeakerProposalStatus.Withdrawn)
            {
                await Send.OkAsync(suggestion.Chapter!, ct);
            }
            else
            {
                AddError(suggestion.Message!);
                await Send.ErrorsAsync(SpeakerTagHttp.StatusCode(suggestion.Status), ct);
            }

            return;
        }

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
