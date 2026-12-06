using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Seeding.Derived;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionParse.Start;

/// <summary>Runs <see cref="StrongsCompositionRunner"/> as a background job on the shared seed job runner (one seed or vocab job at a time), roadmap 0034.14.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<CompositionParseRequest>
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
        Post("composition/parse");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts the text re-parse of the word composition in the background and returns the job with status 202 (operation `compositionParse`, kind `composition`); poll GET maintainer/composition/parse. It rebuilds the text pre-fill from the STEP lexicon and the Strong's dictionary and replaces only confirmed `text-parse` rows; sets of another source (human, ai, vocab) and all proposals stay. With `dryRun` nothing is written: `result.steps[0].counts` holds the diff to the stored rows (`added`, `changed`, `removed`, `unchanged`, `protected`, `pairsAdded`, `pairsRemoved`), the builder counts (`kind:`, `outcome:`, `origin:`, `skip:`) and `lists` the keys per bucket and examples of skipped entries. 409 while another seed or vocab job runs. The job fails with a message when the lexicon or the dictionary is empty.");
    }

    public override async Task HandleAsync(CompositionParseRequest req, CancellationToken ct)
    {
        var dryRun = req.DryRun;
        var job = _runner.TryStart(CompositionParseStatusResponse.Operation, StrongsCompositionStepReport.Kind, async (progress, token) =>
        {
            // The job outlives this request, so it gets its own scope (and with it its own database connection).
            using var scope = _scopeFactory.CreateScope();
            progress.Report(dryRun ? "Previewing the text parse of the word composition" : "Running the text parse of the word composition");
            var result = await scope.ServiceProvider.GetRequiredService<StrongsCompositionRunner>().RunAsync(dryRun, token);

            return new SeedJobResult { Steps = [StrongsCompositionStepReport.From(result)] };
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
