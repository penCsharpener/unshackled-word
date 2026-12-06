using System.Security.Claims;
using FastEndpoints;
using Microsoft.Extensions.DependencyInjection;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using WriteBack = UnshackledWord.Infrastructure.Composition.CompositionVocabWriteBack;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionVocabWriteBack.Start;

/// <summary>Runs <see cref="WriteBack"/> as a background job on the shared seed job runner (one seed or vocab job at a time), roadmap 0034.11.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CompositionVocabWriteBackRequest>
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
        Post("composition/to-vocab");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts the composition to vocab roots write-back in the background and returns the job with status 202; poll GET maintainer/composition/to-vocab. Fills a missing vocab root (insert) or replaces a different one only for a human set; a manual root is never touched, a different root otherwise is listed as conflict; a set from the vocab roots is never written back. Writes go through the audited root edit path (change kind root, signed-in user). With dryRun nothing is written and the job result holds the counts and the per-key lists. 409 while another seed or vocab job runs.");
    }

    public override async Task HandleAsync(CompositionVocabWriteBackRequest req, CancellationToken ct)
    {
        var dryRun = req.DryRun;
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var job = _runner.TryStart(CompositionVocabWriteBackStatusResponse.Operation, WriteBack.Kind, async (progress, token) =>
        {
            // The job outlives this request, so it gets its own scope (and with it its own database connection).
            using var scope = _scopeFactory.CreateScope();
            var step = await scope.ServiceProvider.GetRequiredService<WriteBack>().RunAsync(dryRun, userId, progress, token);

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
