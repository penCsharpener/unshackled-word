using FastEndpoints;
using FluentValidation;
using System.Security.Claims;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.FormFill;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.FillRunEstimate;

/// <summary>Dry run of a form-fill run (roadmap 0037.11): lemma groups, codes, tokens and cost. Nothing is written, no model is called.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<FormFillRunRangeRequest, FormFillRunEstimateResponse>
{
    private readonly FormFillRunService _service;

    public Endpoint(FormFillRunService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("grammar-forms/additions/runs/estimate");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of a form-fill run: the lemma groups of language (grc, hbo, arc), partOfSpeech (empty = all) and tableFilter (table id or prefix such as finite.indicative.*, participle.*; empty = every table) with empty slots, most frequent first, at most limit (1..500, default 20); slots with a proposed or confirmed addition are skipped, rejected ones too unless includeRejected. Returns groups, slots, estimated tokens and cost. 400 for bad input, 404 when no group is left.");
    }

    public override async Task HandleAsync(FormFillRunRangeRequest req, CancellationToken ct)
    {
        var result = await _service.EstimateAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (result.Estimate is null)
        {
            AddError(result.Error ?? "Estimate failed.");
            await Send.ErrorsAsync(FormFillHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.Estimate, ct);
    }
}

public sealed class Validator : Validator<FormFillRunRangeRequest>
{
    public Validator()
    {
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Language).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, FormFillRunService.MaxLimit).When(x => x.Limit is not null);
    }
}
