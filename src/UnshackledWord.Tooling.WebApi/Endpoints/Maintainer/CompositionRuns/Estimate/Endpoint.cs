using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Composition;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionRuns.Estimate;

/// <summary>Dry run of a word composition agent run (roadmap 0034.9): how many entries, which rank range, tokens and cost. Nothing is written, no model is called.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CompositionRunRangeRequest, CompositionRunEstimateResponse>
{
    private readonly CompositionRunService _service;

    public Endpoint(CompositionRunService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("composition/runs/estimate");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of a composition agent run: unchecked entries (no check row; with includeChecked also confirmed ones that are not human) of the language in the rank range, proper names left out, at most limit; batches, estimated tokens and cost. 400 for bad input, 404 for an empty selection.");
    }

    public override async Task HandleAsync(CompositionRunRangeRequest req, CancellationToken ct)
    {
        var result = await _service.EstimateAsync(req, userId: int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), token: ct);

        if (result.Estimate is null)
        {
            AddError(result.Error ?? "Estimate failed.");
            await Send.ErrorsAsync(AgentRunResponses.StatusOf(result.Outcome), ct);

            return;
        }

        await Send.OkAsync(result.Estimate, ct);
    }
}

public sealed class Validator : Validator<CompositionRunRangeRequest>
{
    public Validator()
    {
        Include(new CompositionRunRangeValidator());
    }
}
