using FastEndpoints;
using FluentValidation;
using System.Security.Claims;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.FormFill;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.FillRunStart;

/// <summary>Starts a form-fill run in the background (roadmap 0037.11).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<StartFormFillRunRequest, AgentRunDto>
{
    private readonly FormFillRunService _service;
    private readonly IAgentRunRepository _runs;
    private readonly AgentRunManager _manager;

    public Endpoint(FormFillRunService service, IAgentRunRepository runs, AgentRunManager manager)
    {
        _service = service;
        _runs = runs;
        _manager = manager;
    }

    public override void Configure()
    {
        Post("grammar-forms/additions/runs");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts a form-fill run (language, partOfSpeech, tableFilter, limit, includeRejected, profile, model; optional maxTokens/maxCostUsd, default the admin token cap and the profile caps) and returns the run with status 202. An agent run of mode form-fill: poll GET maintainer/agent-runs/{runId}, cancel and resume with the agent-run routes. It writes only proposed additions (origin ai, run id); a confirmed addition is never changed and nothing is public until a maintainer confirms. GET maintainer/grammar-forms/additions/runs/{runId}/report lists the proposals, the null answers and the rejected slots. 400 for an unusable profile or key, 404 when no group is left.");
    }

    public override async Task HandleAsync(StartFormFillRunRequest req, CancellationToken ct)
    {
        var created = await _service.CreateRunAsync(req, int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);

        if (created.Outcome != FormFillOutcomeKind.Ok)
        {
            AddError(created.Error ?? "Could not start the run.");
            await Send.ErrorsAsync(FormFillHttp.StatusOf(created.Outcome), ct);

            return;
        }

        _manager.TryLaunch(created.RunId);
        var run = await _runs.GetRunAsync(created.RunId, ct);

        await Send.ResponseAsync(AgentRunMapper.ToDto(run!, true), StatusCodes.Status202Accepted, ct);
    }
}

public sealed class Validator : Validator<StartFormFillRunRequest>
{
    public Validator()
    {
        RuleFor(x => x.Profile).NotEmpty();
        RuleFor(x => x.Language).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, FormFillRunService.MaxLimit).When(x => x.Limit is not null);
        RuleFor(x => x.MaxTokens).GreaterThan(0).When(x => x.MaxTokens is not null);
        RuleFor(x => x.MaxCostUsd).GreaterThan(0).When(x => x.MaxCostUsd is not null);
    }
}
