using FastEndpoints;
using Microsoft.Extensions.DependencyInjection;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Composition;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionVocabSync.Start;

/// <summary>Runs <see cref="VocabCompositionSync"/> as a background job on the shared seed job runner (one seed or vocab job at a time), roadmap 0034.10.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CompositionVocabSyncRequest>
{
    private readonly SeedJobRunner _runner;
    private readonly IServiceScopeFactory _scopeFactory;

    public Endpoint(SeedJobRunner runner, IServiceScopeFactory scopeFactory)
    {
        _runner = runner;
        _scopeFactory = scopeFactory;
    }

    public override void Configure()
    {
        Post("composition/vocab-sync");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts the vocab roots to composition sync in the background and returns the job with status 202; poll GET maintainer/composition/vocab-sync. Writes composition sets with source vocab (confirmed for reviewed roots, proposed for roots of the AI or where the text parse disagrees); never replaces a human or confirmed AI set; idempotent. With dryRun nothing is written and the job result holds the counts and lists. 409 while another seed or vocab job runs.");
    }

    public override async Task HandleAsync(CompositionVocabSyncRequest req, CancellationToken ct)
    {
        var dryRun = req.DryRun;
        var job = _runner.TryStart(CompositionVocabSyncStatusResponse.Operation, VocabCompositionSync.Kind, async (progress, token) =>
        {
            // The job outlives this request, so it gets its own scope (and with it its own database connection).
            using var scope = _scopeFactory.CreateScope();
            var step = await scope.ServiceProvider.GetRequiredService<VocabCompositionSync>().RunAsync(dryRun, progress, token);

            return new SeedJobResult { Steps = [step] };
        });

        if (job is null)
        {
            AddError("Another seed or vocab job is already running.");
            await Send.ErrorsAsync(StatusCodes.Status409Conflict, ct);

            return;
        }

        await Send.ResponseAsync(job, StatusCodes.Status202Accepted, ct);
    }
}
