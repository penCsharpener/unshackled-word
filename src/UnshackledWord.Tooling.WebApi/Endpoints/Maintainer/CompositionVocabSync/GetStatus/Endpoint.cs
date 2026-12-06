using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionVocabSync.GetStatus;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<CompositionVocabSyncStatusResponse>
{
    private readonly SeedJobRunner _runner;

    public Endpoint(SeedJobRunner runner)
    {
        _runner = runner;
    }

    public override void Configure()
    {
        Get("composition/vocab-sync");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "The running or last vocab roots to composition job with its result (counts and lists); job is null when the last job was another operation or none ran since the API started.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var job = _runner.Snapshot();

        await Send.OkAsync(new CompositionVocabSyncStatusResponse { Job = job?.Operation == CompositionVocabSyncStatusResponse.Operation ? job : null }, ct);
    }
}
