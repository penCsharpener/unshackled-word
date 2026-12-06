using FastEndpoints;
using FluentValidation;
using System.Security.Claims;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.StrongsGerman;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.RunEstimate;

/// <summary>Dry run of a bulk translation run (roadmap 0036.2): entries, texts, tokens and cost. Nothing is written, no model is called.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StrongsGermanRunRangeRequest, StrongsGermanRunEstimateResponse>
{
    private readonly StrongsGermanTranslateService _service;

    public Endpoint(StrongsGermanTranslateService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("strongs-german/runs/estimate");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of a bulk translation: the entries without any German text (lexicon text, derivation, Strong's definition), most frequent first, at most limit (1..500, default 100); includeRejected also asks entries a former run had rejected. Returns entries, texts, estimated tokens and cost. 400 for bad input, 404 when no entry is left.");
    }

    public override async Task HandleAsync(StrongsGermanRunRangeRequest req, CancellationToken ct)
    {
        var result = await _service.EstimateAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (result.Estimate is null)
        {
            AddError(result.Error ?? "Estimate failed.");
            await Send.ErrorsAsync(StrongsGermanHttp.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.Estimate, ct);
    }
}

public sealed class Validator : Validator<StrongsGermanRunRangeRequest>
{
    public Validator()
    {
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, StrongsGermanTranslateService.MaxLimit).When(x => x.Limit is not null);
    }
}
