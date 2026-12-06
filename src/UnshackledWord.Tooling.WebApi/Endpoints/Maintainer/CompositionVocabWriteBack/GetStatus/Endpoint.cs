using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionVocabWriteBack.GetStatus;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<CompositionVocabWriteBackStatusResponse>
{
    private readonly SeedJobRunner _runner;

    public Endpoint(SeedJobRunner runner)
    {
        _runner = runner;
    }

    public override void Configure()
    {
        Get("composition/to-vocab");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "The running or last composition to vocab roots job with its result (counts and per-key lists); job is null when the last job was another operation or none ran since the API started.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var job = _runner.Snapshot();

        await Send.OkAsync(new CompositionVocabWriteBackStatusResponse { Job = job?.Operation == CompositionVocabWriteBackStatusResponse.Operation ? job : null }, ct);
    }
}
