using FastEndpoints;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Composition;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionRuns.Report;

public sealed class ReportRequest
{
    public int RunId { get; set; }
}

/// <summary>Run report of a word composition agent run (roadmap 0034.9): the rejected and flagged entries, linked to the Strong's page by the client.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReportRequest, CompositionRunReportResponse>
{
    private readonly CompositionRunRepository _repository;
    private readonly IAgentRunRepository _runs;

    public Endpoint(CompositionRunRepository repository, IAgentRunRepository runs)
    {
        _repository = repository;
        _runs = runs;
    }

    public override void Configure()
    {
        Get("composition/runs/{runId}/report");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Run report of a composition agent run: entries the run rejected (rule broken) or flagged (unsure, outside the candidates or against a confirmed set; nothing written). 404 for an unknown run or a run of another mode.");
    }

    public override async Task HandleAsync(ReportRequest req, CancellationToken ct)
    {
        var run = await _runs.GetRunAsync(req.RunId, ct);

        if (run is null || run.Mode != AgentModes.Composition)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.OkAsync(await _repository.GetReportAsync(req.RunId, ct), ct);
    }
}
