using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Composition;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionRuns.Start;

/// <summary>Starts a word composition agent run in the background (roadmap 0034.9).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StartCompositionRunRequest, AgentRunDto>
{
    private readonly CompositionRunService _service;
    private readonly IAgentRunRepository _runs;
    private readonly AgentRunManager _manager;

    public Endpoint(CompositionRunService service, IAgentRunRepository runs, AgentRunManager manager)
    {
        _service = service;
        _runs = runs;
        _manager = manager;
    }

    public override void Configure()
    {
        Post("composition/runs");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts a composition agent run (language, fromRank, toRank, limit, batchSize, profile, model, includeChecked; optional maxTokens/maxCostUsd) and returns the run with status 202. The run is an agent run of mode composition: poll GET maintainer/agent-runs/{runId} (cost, tokens, status note with the counts), cancel and resume with the agent-run routes. It writes only proposed check and link rows (source ai, the run id); confirmed rows are never changed, an entry with a human set is never asked. GET maintainer/composition/runs/{runId}/report lists rejected and flagged entries. 400 for an unusable profile or bad range, 404 for an empty selection.");
    }

    public override async Task HandleAsync(StartCompositionRunRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var created = await _service.CreateRunAsync(req, userId, ct);

        if (created.Outcome != AgentRunPrepareOutcome.Ok)
        {
            AddError(created.Error ?? "Could not start the run.");
            await Send.ErrorsAsync(AgentRunResponses.StatusOf(created.Outcome), ct);

            return;
        }

        _manager.TryLaunch(created.RunId);
        var run = await _runs.GetRunAsync(created.RunId, ct);

        await Send.ResponseAsync(AgentRunMapper.ToDto(run!, true), StatusCodes.Status202Accepted, ct);
    }
}

public sealed class Validator : Validator<StartCompositionRunRequest>
{
    public Validator()
    {
        Include(new CompositionRunRangeValidator());
        RuleFor(x => x.MaxTokens).GreaterThan(0).When(x => x.MaxTokens is not null);
        RuleFor(x => x.MaxCostUsd).GreaterThan(0).When(x => x.MaxCostUsd is not null);
    }
}
