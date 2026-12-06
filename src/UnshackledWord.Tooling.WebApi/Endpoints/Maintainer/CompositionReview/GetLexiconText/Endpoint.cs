using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.GetLexiconText;

/// <summary>The English lexicon texts of one entry for the review dialog of the tab "Wortbildung" (roadmap 0034.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<GetCompositionEntryRequest, CompositionLexiconTextResponse>
{
    private readonly CompositionReviewService _service;

    public Endpoint(CompositionReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("composition/entries/{strongs}/lexicon");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Lexicon texts of one entry for the composition review: the STEP lexicon text (markup stripped, shortened) and the Open Scriptures Strong's dictionary row of its base number (derivation, definition, KJV). 400 for a malformed key, 404 when neither text exists.");
    }

    public override async Task HandleAsync(GetCompositionEntryRequest req, CancellationToken ct)
    {
        var result = await _service.GetLexiconTextAsync(req.Strongs, ct);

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
