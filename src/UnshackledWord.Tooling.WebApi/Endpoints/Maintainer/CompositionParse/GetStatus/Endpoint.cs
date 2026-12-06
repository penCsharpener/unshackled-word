using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionParse.GetStatus;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<CompositionParseStatusResponse>
{
    private readonly SeedJobRunner _runner;

    public Endpoint(SeedJobRunner runner)
    {
        _runner = runner;
    }

    public override void Configure()
    {
        Get("composition/parse");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "The running or last text re-parse job with its result (counts and key lists); job is null when the last job was another operation or none ran since the API started.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var job = _runner.Snapshot();

        await Send.OkAsync(new CompositionParseStatusResponse { Job = job?.Operation == CompositionParseStatusResponse.Operation ? job : null }, ct);
    }
}
