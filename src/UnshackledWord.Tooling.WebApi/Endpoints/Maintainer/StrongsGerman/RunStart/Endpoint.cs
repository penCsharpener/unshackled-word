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

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.RunStart;

/// <summary>Starts a bulk translation run in the background (roadmap 0036.2).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StartStrongsGermanRunRequest, AgentRunDto>
{
    private readonly StrongsGermanTranslateService _service;
    private readonly IAgentRunRepository _runs;
    private readonly AgentRunManager _manager;

    public Endpoint(StrongsGermanTranslateService service, IAgentRunRepository runs, AgentRunManager manager)
    {
        _service = service;
        _runs = runs;
        _manager = manager;
    }

    public override void Configure()
    {
        Post("strongs-german/runs");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts a bulk translation run (limit, includeRejected, profile, model; optional maxTokens/maxCostUsd, default the profile caps) and returns the run with status 202. An agent run of mode strongs-german: poll GET maintainer/agent-runs/{runId}, cancel and resume with the agent-run routes. It writes only proposals (source ai, run id); an approved text is never changed. GET maintainer/strongs-german/runs/{runId}/report lists the proposals and the rejected texts. 400 for an unusable profile or key, 404 when no entry is left.");
    }

    public override async Task HandleAsync(StartStrongsGermanRunRequest req, CancellationToken ct)
    {
        var created = await _service.CreateRunAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (created.Outcome != StrongsGermanOutcome.Ok)
        {
            AddError(created.Error ?? "Could not start the run.");
            await Send.ErrorsAsync(StrongsGermanHttp.StatusOf(created.Outcome), ct);

            return;
        }

        _manager.TryLaunch(created.RunId);
        var run = await _runs.GetRunAsync(created.RunId, ct);

        await Send.ResponseAsync(AgentRunMapper.ToDto(run!, true), StatusCodes.Status202Accepted, ct);
    }
}

public sealed class Validator : Validator<StartStrongsGermanRunRequest>
{
    public Validator()
    {
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, StrongsGermanTranslateService.MaxLimit).When(x => x.Limit is not null);
        RuleFor(x => x.MaxTokens).GreaterThan(0).When(x => x.MaxTokens is not null);
        RuleFor(x => x.MaxCostUsd).GreaterThan(0).When(x => x.MaxCostUsd is not null);
    }
}
