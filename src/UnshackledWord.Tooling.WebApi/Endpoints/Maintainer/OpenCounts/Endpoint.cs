using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.OpenCounts;

/// <summary>Open items per review queue for the maintainer tab of the dashboard (roadmap 0046.3).</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<OpenCountsResponse>
{
    private readonly IOpenCountsRepository _repository;

    public Endpoint(IOpenCountsRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get("open-counts");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Maintainer: open items per review queue (agent, lxx, notes, speakers, tsk, printLayouts).");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "private, no-store";
        await Send.OkAsync(await _repository.GetAsync(ct), ct);
    }
}
