using System.Security.Claims;
using FastEndpoints;
using FluentValidation;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.RunStart;

/// <summary>Starts a speaker-tag run in the background (roadmap 0041.8b).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StartSpeakerRunRequest, AgentRunDto>
{
    private readonly SpeakerRunService _service;
    private readonly IAgentRunRepository _runs;
    private readonly AgentRunManager _manager;

    public Endpoint(SpeakerRunService service, IAgentRunRepository runs, AgentRunManager manager)
    {
        _service = service;
        _runs = runs;
        _manager = manager;
    }

    public override void Configure()
    {
        Post("speakers/ai/runs");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts a speaker-tag run (the fields of the estimate, optional maxTokens/maxCostUsd, withoutCalibration) and returns the run with "
                                 + "status 202. Poll GET maintainer/agent-runs/{runId} and maintainer/speakers/ai/runs/{runId}/report; cancel and resume with the "
                                 + "agent-run routes. It writes only proposals. 400 for bad input, an unusable profile or key, or a needed calibration without "
                                 + "withoutCalibration; 404 when nothing is left; 409 while a speaker-tag run is active.");
    }

    public override async Task HandleAsync(StartSpeakerRunRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        var created = await _service.CreateRunAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (created.Outcome != SpeakerRunOutcomeKind.Ok)
        {
            AddError(created.Error ?? "Could not start the run.");
            await Send.ErrorsAsync(SpeakerAiHttp.StatusOf(created.Outcome), ct);
            return;
        }

        _manager.TryLaunch(created.RunId);
        var run = await _runs.GetRunAsync(created.RunId, ct);

        await Send.ResponseAsync(AgentRunMapper.ToDto(run!, true), StatusCodes.Status202Accepted, ct);
    }
}

public sealed class Validator : Validator<StartSpeakerRunRequest>
{
    public Validator()
    {
        Include(new SpeakerRunRangeValidator());
        RuleFor(x => x.MaxTokens).GreaterThan(0).When(x => x.MaxTokens is not null);
        RuleFor(x => x.MaxCostUsd).GreaterThan(0).When(x => x.MaxCostUsd is not null);
    }
}
