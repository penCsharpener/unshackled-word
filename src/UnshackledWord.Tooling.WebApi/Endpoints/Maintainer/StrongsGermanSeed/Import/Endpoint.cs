using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.StrongsGerman;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGermanSeed.Import;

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
        Post("strongs-german/seed/import");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts the seed import of the German Strong's texts in the background from `assets/seed/strongs-german/texts.csv` (roadmap 0036). Per key and kind: an approved seed text is inserted when there is no local approved text, skipped when equal, and replaces a differing local approved text only when its source ranks equal or higher (`human` > `ai`), otherwise the local text is kept (`keptHuman`); a written approved text discards the local proposal. A proposed seed text never replaces or touches an approved text: it is inserted only when there is neither an approved text nor a proposal (`proposalsInserted`), otherwise not applied (`proposalsKept` = `keptLocalProposal` + `skippedProposal`). Keys whose English source is missing here are imported anyway (`unknownKeys`). A second import changes 0 rows. Returns the job with status 202 (operation `strongsGermanSeedImport`, kind `strongs-german`; `result.steps[0].counts` inserted/updated/unchanged/keptHuman/proposalsInserted/proposalsKept/keptLocalProposal/skippedProposal/skipped/unknownKeys, `lists.skippedRows`); poll GET maintainer/seed/status. 409 while another seed job runs, 422 when the assets folder is not reachable.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        using (var scope = _scopeFactory.CreateScope())
        {
            var unavailable = scope.ServiceProvider.GetRequiredService<StrongsGermanSeedService>().CheckAvailable();

            if (unavailable is not null)
            {
                AddError(unavailable);
                await Send.ErrorsAsync(StatusCodes.Status422UnprocessableEntity, ct);

                return;
            }
        }

        var job = _runner.TryStart(StrongsGermanSeedJobs.ImportOperation, UnshackledWord.Infrastructure.Seed.StrongsGerman.StrongsGermanSeed.Kind, async (progress, token) =>
        {
            using var scope = _scopeFactory.CreateScope();
            var step = await scope.ServiceProvider.GetRequiredService<StrongsGermanSeedService>().ImportAsync(false, null, progress, token);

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
