using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Speakers.ResetSpeakerTags;

/// <summary>Maintainer removes the own tags of a range, so the source shows again (roadmap 0041.6); any other user suggests that (roadmap 0041.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ResetSpeakerTagsRequest, object>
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
        Delete("tags");
        Group<RouteGroupConfig>();
        Description(b => b.Accepts<ResetSpeakerTagsRequest>("application/json")
            .Produces<GetSpeakerChapterResponse>(200).Produces<SpeakerProposalCreatedResponse>(202).ProducesProblem(400).ProducesProblem(404).ProducesProblem(409));
        Summary(s => s.Summary = "Logged-in user (others than Admin/Maintainer only suggest it, 202). Admin/Maintainer: removes the own speaker tags of the original words `from`..`to` of one chapter and answers with the chapter.");
    }

    public override async Task HandleAsync(ResetSpeakerTagsRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (!User.HasWriteRole())
        {
            var suggestion = await _proposals.SuggestResetAsync(userId, req, ct);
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
