using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerAi.RunReport;

public sealed class ReportRequest
{
    public int RunId { get; set; }
}

/// <summary>Report of a speaker-tag run (roadmap 0041.8b).</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ReportRequest, SpeakerRunReportResponse>
{
    private readonly SpeakerRunService _service;

    public Endpoint(SpeakerRunService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("speakers/ai/runs/{runId}/report");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Report of a speaker-tag run: passage counts, proposals by review state, the unknown, refused and failed places and, for a "
                                 + "calibration, the agreement with the source and every deviation. 404 for an unknown run or a run of another mode.");
    }

    public override async Task HandleAsync(ReportRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";

        if (await _service.GetReportAsync(req.RunId, ct) is not { } report)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        await Send.OkAsync(report, ct);
    }
}
