using FastEndpoints;
using FluentValidation;
using System.Security.Claims;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.Glosses;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.GlossRunStart;

/// <summary>Starts a form-gloss run in the background (roadmap 0037.7).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StartFormGlossRunRequest, AgentRunDto>
{
    private readonly FormGlossRunService _service;
    private readonly IAgentRunRepository _runs;
    private readonly AgentRunManager _manager;

    public Endpoint(FormGlossRunService service, IAgentRunRepository runs, AgentRunManager manager)
    {
        _service = service;
        _runs = runs;
        _manager = manager;
    }

    public override void Configure()
    {
        Post("grammar-forms/glosses/runs");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts a German form-gloss run (language, partOfSpeech, limit, includeRejected, profile, model; optional maxTokens/maxCostUsd, default the admin token cap and the profile caps) and returns the run with status 202. An agent run of mode form-gloss: poll GET maintainer/agent-runs/{runId}, cancel and resume with the agent-run routes. It writes only proposed glosses (source ai, run id); a confirmed or human gloss is never changed, and nothing is public. GET maintainer/grammar-forms/glosses/runs/{runId}/report lists the proposals and the rejected answers. 400 for an unusable profile or key, 404 when no group is left.");
    }

    public override async Task HandleAsync(StartFormGlossRunRequest req, CancellationToken ct)
    {
        var created = await _service.CreateRunAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (created.Outcome != FormGlossOutcome.Ok)
        {
            AddError(created.Error ?? "Could not start the run.");
            await Send.ErrorsAsync(FormGlossHttp.StatusOf(created.Outcome), ct);

            return;
        }

        _manager.TryLaunch(created.RunId);
        var run = await _runs.GetRunAsync(created.RunId, ct);

        await Send.ResponseAsync(AgentRunMapper.ToDto(run!, true), StatusCodes.Status202Accepted, ct);
    }
}

public sealed class Validator : Validator<StartFormGlossRunRequest>
{
    public Validator()
    {
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Language).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, FormGlossRunService.MaxLimit).When(x => x.Limit is not null);
        RuleFor(x => x.MaxTokens).GreaterThan(0).When(x => x.MaxTokens is not null);
        RuleFor(x => x.MaxCostUsd).GreaterThan(0).When(x => x.MaxCostUsd is not null);
    }
}
