using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionReview.ListProposals;

/// <summary>Entries with a proposal, paged, each with the confirmed set beside it (roadmap 0034.13).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ListCompositionProposalsRequest, ListCompositionProposalsResponse>
{
    private readonly CompositionReviewService _service;

    public Endpoint(CompositionReviewService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("composition/proposals");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Lists the entries that have a proposed composition set, by key, with the confirmed set beside each. Filters: lang (greek, hebrew, aramaic), runId, confidence (only high: every stored proposal is high, low answers are flagged in the run report and never written); page (1-based) and pageSize (1..200, default 50).");
    }

    public override async Task HandleAsync(ListCompositionProposalsRequest req, CancellationToken ct)
    {
        var result = await _service.ListAsync(req, ct);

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

public sealed class Validator : Validator<ListCompositionProposalsRequest>
{
    public Validator()
    {
        RuleFor(x => x.Lang).Must(l => CompositionReviewMapper.LanguageId(l) is not null).When(x => !string.IsNullOrWhiteSpace(x.Lang)).WithMessage("lang must be greek, hebrew or aramaic.");
        RuleFor(x => x.RunId).GreaterThan(0).When(x => x.RunId is not null);
        RuleFor(x => x.Confidence).Must(c => string.Equals(c?.Trim(), CompositionReviewMapper.HighConfidence, StringComparison.OrdinalIgnoreCase))
            .When(x => !string.IsNullOrWhiteSpace(x.Confidence)).WithMessage("confidence must be high (proposals of lower confidence are never stored).");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, CompositionReviewService.MaxPageSize);
    }
}
