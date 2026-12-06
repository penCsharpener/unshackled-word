using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.Composition;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionSeed.Import;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<SeedJobResponse>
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
        Post("composition/seed/import");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts the word composition seed import in the background from `assets/seed/composition/checks.csv` and `links.csv` (roadmap 0034.14). One Strong's key is one set (check row plus its links): a key without a local set is inserted, an equal set is skipped, a differing seed set replaces the confirmed rows of that key only when its source ranks equal or higher (`human` > `ai` > `vocab` > `text-parse`), otherwise the local set is kept (`keptHuman` for a local `human` set, `keptHigher` for the others). Proposals are never touched, a key missing in the lexicon is imported anyway (`unknownKeys`). A second import changes 0 rows. Returns the job with status 202 (operation `compositionSeedImport`, kind `composition`; `result.steps[0].counts` inserted/updated/unchanged/keptHuman/keptHigher/skipped/unknownKeys, `lists.skippedRows`); poll GET maintainer/seed/status. 409 while another seed job runs, 422 when the assets folder is not reachable.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        using (var scope = _scopeFactory.CreateScope())
        {
            var unavailable = scope.ServiceProvider.GetRequiredService<CompositionSeedService>().CheckAvailable();

            if (unavailable is not null)
            {
                AddError(unavailable);
                await Send.ErrorsAsync(StatusCodes.Status422UnprocessableEntity, ct);

                return;
            }
        }

        var job = _runner.TryStart(CompositionSeedJobs.ImportOperation, UnshackledWord.Infrastructure.Seed.Composition.CompositionSeed.Kind, async (progress, token) =>
        {
            using var scope = _scopeFactory.CreateScope();
            var step = await scope.ServiceProvider.GetRequiredService<CompositionSeedService>().ImportAsync(false, null, progress, token);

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
