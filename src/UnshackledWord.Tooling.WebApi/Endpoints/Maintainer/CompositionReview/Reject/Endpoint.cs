using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.Reject;

/// <summary>Rejects composition proposals (roadmap 0034.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<RejectCompositionProposalsRequest, CompositionReviewResponse>
{
    private readonly CompositionReviewService _service;

    public Endpoint(CompositionReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("composition/proposals/reject");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Rejects proposals: deletes only the proposed links and the proposed check row of each key (at most 500); the confirmed set stays. One key without a proposal answers 409; several keys answer 200 with done, skipped and the new state of each done entry.");
    }

    public override async Task HandleAsync(RejectCompositionProposalsRequest req, CancellationToken ct)
    {
        var result = await _service.RejectAsync(req, ct);

        if (result.Outcome != CompositionReviewOutcome.Ok)
        {
            foreach (var error in result.Errors)
            {
                AddError(error);
            }

            await Send.ErrorsAsync(CompositionReviewHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.Value!, ct);
    }
}

public sealed class Validator : Validator<RejectCompositionProposalsRequest>
{
    public Validator()
    {
        RuleFor(x => x.Keys).NotNull().Must(k => k is { Count: > 0 } && k.Count <= CompositionReviewService.MaxKeys).WithMessage($"Give 1 to {CompositionReviewService.MaxKeys} keys.");
        RuleForEach(x => x.Keys).Must(StrongsComposition.IsValidKey).WithMessage("'{PropertyValue}' is not a Strong's key such as G0094.").When(x => x.Keys is not null);
    }
}
