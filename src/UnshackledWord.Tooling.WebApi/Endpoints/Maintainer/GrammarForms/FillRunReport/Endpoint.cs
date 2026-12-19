using FastEndpoints;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.FormFill;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.FillRunReport;

public sealed class ReportRequest
{
    public int RunId { get; set; }
}

/// <summary>Run report of a form-fill run (roadmap 0037.11): the proposals it wrote and the answers it rejected.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReportRequest, FormFillRunReportResponse>
{
    private readonly FormFillRepository _repository;
    private readonly IAgentRunRepository _runs;

    public Endpoint(FormFillRepository repository, IAgentRunRepository runs)
    {
        _repository = repository;
        _runs = runs;
    }

    public override void Configure()
    {
        Get("grammar-forms/additions/runs/{runId}/report");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Run report of a form-fill run: proposals (additions written by the run with their review status) and items (kind null = the model said there is no such form, rejected = validator refused after the retry, extra = slot not asked; with lemmaKey, code, form, reason). 404 for an unknown run or a run of another mode.");
    }

    public override async Task HandleAsync(ReportRequest req, CancellationToken ct)
    {
        var run = await _runs.GetRunAsync(req.RunId, ct);

        if (run is null || run.Mode != AgentModes.FormFill)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.OkAsync(await _repository.GetReportAsync(req.RunId, ct), ct);
    }
}
