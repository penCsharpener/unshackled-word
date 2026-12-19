using FastEndpoints;
using FluentValidation;
using System.Security.Claims;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.Glosses;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.GlossRunEstimate;

/// <summary>Dry run of a form-gloss run (roadmap 0037.7): lemma groups, codes, tokens and cost. Nothing is written, no model is called.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<FormGlossRunRangeRequest, FormGlossRunEstimateResponse>
{
    private readonly FormGlossRunService _service;

    public Endpoint(FormGlossRunService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("grammar-forms/glosses/runs/estimate");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of a German form-gloss run: the lemma groups of language (grc, hbo, arc) and partOfSpeech (empty = all) whose attested or added codes have no proposed or confirmed gloss, most frequent first, at most limit (1..500, default 20); includeRejected also asks codes a former run had rejected. Returns groups, codes, estimated tokens and cost. 400 for bad input, 404 when no group is left.");
    }

    public override async Task HandleAsync(FormGlossRunRangeRequest req, CancellationToken ct)
    {
        var result = await _service.EstimateAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (result.Estimate is null)
        {
            AddError(result.Error ?? "Estimate failed.");
            await Send.ErrorsAsync(FormGlossHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.Estimate, ct);
    }
}

public sealed class Validator : Validator<FormGlossRunRangeRequest>
{
    public Validator()
    {
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Language).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, FormGlossRunService.MaxLimit).When(x => x.Limit is not null);
    }
}
