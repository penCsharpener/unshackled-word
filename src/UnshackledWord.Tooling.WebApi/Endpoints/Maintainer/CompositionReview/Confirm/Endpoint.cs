using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.Confirm;

/// <summary>Confirms composition proposals: explicit keys or the bulk of a run (roadmap 0034.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ConfirmCompositionProposalsRequest, CompositionReviewResponse>
{
    private readonly CompositionReviewService _service;

    public Endpoint(CompositionReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("composition/proposals/confirm");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Confirms proposals: the proposed set moves over the confirmed one (check row and links, one transaction per key; the confirmed row keeps its source and run id, the user becomes the reviewer). Body: keys[] (at most 500), or runId with confidence high for the bulk of one run. A human confirmed set is never replaced by a bulk and by keys only with one key and replaceHuman true. Every key is re-checked for a cycle against today's confirmed sets. One key that cannot be confirmed answers 404/409/400 (no proposal, human set, cycle); several keys or a bulk answer 200 with done, skipped (reason per key) and, for keys, the new state of each done entry.");
    }

    public override async Task HandleAsync(ConfirmCompositionProposalsRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _service.ConfirmAsync(req, userId, ct);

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

public sealed class Validator : Validator<ConfirmCompositionProposalsRequest>
{
    public Validator()
    {
        RuleFor(x => x).Must(x => (x.Keys is { Count: > 0 }) != (x.RunId is not null)).WithMessage("Give either keys or runId (with confidence high), not both and not neither.");
        RuleFor(x => x.Keys).Must(k => k is null || k.Count <= CompositionReviewService.MaxKeys).WithMessage($"At most {CompositionReviewService.MaxKeys} keys at once.");
        RuleForEach(x => x.Keys).Must(StrongsComposition.IsValidKey).WithMessage("'{PropertyValue}' is not a Strong's key such as G0094.").When(x => x.Keys is not null);
        RuleFor(x => x.RunId).GreaterThan(0).When(x => x.RunId is not null);
        RuleFor(x => x.Confidence).Must(c => string.Equals(c?.Trim(), CompositionReviewMapper.HighConfidence, StringComparison.OrdinalIgnoreCase))
            .When(x => x.RunId is not null).WithMessage("A bulk confirm needs confidence high.");
        RuleFor(x => x.ReplaceHuman).Must((x, replace) => !replace || (x.RunId is null && x.Keys is { Count: 1 })).WithMessage("replaceHuman needs exactly one key.");
    }
}
