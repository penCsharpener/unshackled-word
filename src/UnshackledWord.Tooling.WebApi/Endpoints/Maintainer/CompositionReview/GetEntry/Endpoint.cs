using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.GetEntry;

/// <summary>The confirmed and the proposed set of one entry with both check rows, for the editor and the review (roadmap 0034.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<GetCompositionEntryRequest, CompositionEntryResponse>
{
    private readonly CompositionReviewService _service;

    public Endpoint(CompositionReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("composition/entries/{strongs}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Word composition editor read: the entry's lexicon data, the public state (confirmed check only) and both sets (confirmed and proposed) with source, note, run, user and the parts with their lexicon words. 400 for a malformed key, 404 for a key that is not in the lexicon and holds no composition rows.");
    }

    public override async Task HandleAsync(GetCompositionEntryRequest req, CancellationToken ct)
    {
        var result = await _service.GetEntryAsync(req.Strongs, ct);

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

public sealed class Validator : Validator<GetCompositionEntryRequest>
{
    public Validator()
    {
        RuleFor(x => x.Strongs).Must(StrongsComposition.IsValidKey).WithMessage("strongs must be a Strong's key such as G0094 or H1254A.");
    }
}
