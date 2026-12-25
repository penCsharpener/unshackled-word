using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutsSeed.Import;

[RequiresLogin]
public sealed class Endpoint : Endpoint<ImportPrintLayoutsRequest, SeedJobResponse>
{
    public const string Operation = "printLayoutsImport";

    private readonly SeedJobRunner _runner;
    private readonly IServiceScopeFactory _scopeFactory;

    public Endpoint(SeedJobRunner runner, IServiceScopeFactory scopeFactory)
    {
        _runner = runner;
        _scopeFactory = scopeFactory;
    }

    public override void Configure()
    {
        Post("print-layouts/import");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts the import of the printed editions in the background from `assets/seed/print-layouts` (roadmap 0040.14). Editions are matched by their key, else by an ISBN. Missing editions and pages are inserted; what a seed import wrote is replaced by the file; what was changed here and differs is kept and listed; data only in the database is kept unless `mirror` is true. Suggestions are never touched. Entries breaking the rules of saving are skipped and named. Audit source `import`, no user. Returns the job with status 202 (operation `printLayoutsImport`, kind `printLayouts`; `result.steps[0].counts` editions*/pages* Inserted/Updated/Unchanged/Deleted, skipped, conflicts; `lists.skippedRows`, `lists.conflicts`); poll GET maintainer/seed/status. 409 while another seed job runs, 422 when the assets folder is not reachable.");
    }

    public override async Task HandleAsync(ImportPrintLayoutsRequest req, CancellationToken ct)
    {
        using (var scope = _scopeFactory.CreateScope())
        {
            var unavailable = scope.ServiceProvider.GetRequiredService<PrintLayoutSeedService>().CheckAvailable();

            if (unavailable is not null)
            {
                AddError(unavailable);
                await Send.ErrorsAsync(StatusCodes.Status422UnprocessableEntity, ct);

                return;
            }
        }

        var mirror = req.Mirror;
        var job = _runner.TryStart(Operation, PrintLayoutSeed.Kind, async (progress, token) =>
        {
            using var scope = _scopeFactory.CreateScope();
            var step = await scope.ServiceProvider.GetRequiredService<PrintLayoutSeedService>().ImportAsync(mirror, null, progress, token);

            return new SeedJobResult { Steps = [step] };
        });

        if (job is null)
        {
            AddError("Another seed job or export is already running.");
            await Send.ErrorsAsync(StatusCodes.Status409Conflict, ct);

            return;
        }

        await Send.ResponseAsync(job, StatusCodes.Status202Accepted, ct);
    }
}
