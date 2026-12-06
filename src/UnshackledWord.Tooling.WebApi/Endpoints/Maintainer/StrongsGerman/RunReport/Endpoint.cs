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

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.RunReport;

public sealed class ReportRequest
{
    public int RunId { get; set; }
}

/// <summary>Run report of a bulk translation run (roadmap 0036.2): the proposals it wrote and the texts it rejected.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReportRequest, StrongsGermanRunReportResponse>
{
    private readonly StrongsGermanRunRepository _repository;
    private readonly IAgentRunRepository _runs;

    public Endpoint(StrongsGermanRunRepository repository, IAgentRunRepository runs)
    {
        _repository = repository;
        _runs = runs;
    }

    public override void Configure()
    {
        Get("strongs-german/runs/{runId}/report");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Run report of a strongs-german run: proposals (key, kind, text; the proposals that still wait) and items (key, kind, reason: texts the validator rejected or that were too long). 404 for an unknown run or a run of another mode.");
    }

    public override async Task HandleAsync(ReportRequest req, CancellationToken ct)
    {
        var run = await _runs.GetRunAsync(req.RunId, ct);

        if (run is null || run.Mode != AgentModes.StrongsGerman)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.OkAsync(await _repository.GetReportAsync(req.RunId, ct), ct);
    }
}
