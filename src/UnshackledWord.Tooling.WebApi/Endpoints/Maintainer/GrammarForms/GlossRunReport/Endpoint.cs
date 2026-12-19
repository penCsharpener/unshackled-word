using FastEndpoints;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.GrammarForms.Glosses;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.GlossRunReport;

public sealed class ReportRequest
{
    public int RunId { get; set; }
}

/// <summary>Run report of a form-gloss run (roadmap 0037.7): the proposals it wrote and the answers it rejected.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReportRequest, FormGlossRunReportResponse>
{
    private readonly FormGlossRepository _repository;
    private readonly IAgentRunRepository _runs;

    public Endpoint(FormGlossRepository repository, IAgentRunRepository runs)
    {
        _repository = repository;
        _runs = runs;
    }

    public override void Configure()
    {
        Get("grammar-forms/glosses/runs/{runId}/report");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Run report of a form-gloss run: proposals (lemmaKey, code, suffix, gloss; the proposals that still wait) and items (lemmaKey, code, suffix, reason: answers the validator rejected, codes the model left out or added). 404 for an unknown run or a run of another mode.");
    }

    public override async Task HandleAsync(ReportRequest req, CancellationToken ct)
    {
        var run = await _runs.GetRunAsync(req.RunId, ct);

        if (run is null || run.Mode != AgentModes.FormGloss)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.OkAsync(await _repository.GetReportAsync(req.RunId, ct), ct);
    }
}
