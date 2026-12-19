using FastEndpoints;
using Microsoft.Extensions.DependencyInjection;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.StartRebuild;

/// <summary>Runs <see cref="GrammarFormsRebuildService"/> as a background job on the shared seed job runner (one seed job at a time).</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<StartGrammarFormsRebuildResponse>
{
    private readonly SeedJobRunner _runner;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IGrammarFormsRepository _repository;

    public Endpoint(SeedJobRunner runner, IServiceScopeFactory scopeFactory, IGrammarFormsRepository repository)
    {
        _runner = runner;
        _scopeFactory = scopeFactory;
        _repository = repository;
    }

    /// <summary>Count and list name of the added forms that became attested in <c>result.steps[0]</c>.</summary>
    public const string AttestedAdditionsList = "attestedAdditions";

    public override void Configure()
    {
        Post("grammar-forms/rebuild");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Starts a rebuild of the Grammatik forms tables in the background and returns the job with status 202; poll GET maintainer/grammar-forms/status. The rebuild copies the added forms in; `result.steps[0]` counts and lists (`attestedAdditions`) the added forms that the sources now attest (they stay until a maintainer removes them). 409 while a rebuild (also of SeedDb) or another seed job runs.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        // A rebuild of another process (SeedDb) holds the advisory lock: answer 409 now instead of a skipped job later.
        if (await _repository.IsRebuildLockHeldAsync(ct))
        {
            await ConflictAsync("A grammar forms rebuild is already running.", ct);

            return;
        }

        var job = _runner.TryStart(StartGrammarFormsRebuildResponse.Operation, "all", async (progress, token) =>
        {
            // The job outlives this request, so it gets its own scope (and with it its own database connections).
            using var scope = _scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<GrammarFormsRebuildService>();

            progress.Report("Grammar forms rebuild (Greek NT)");
            var result = await service.RebuildAsync(token);

            switch (result.Status)
            {
                case GrammarFormsRebuildStatus.Succeeded:
                    progress.Report($"Run {result.RunId}: {result.Groups} groups, {result.Rows} rows, {result.SkippedWords} words skipped, {result.DurationMs / 1000.0:F1} s");
                    var attested = result.AttestedAdditions ?? [];

                    // Added forms (0037.6b) that the sources now attest: listed for the maintainer, never removed automatically.
                    return new SeedJobResult
                    {
                        Steps =
                        [
                            new SeedStepReport { Kind = "grammar-forms", Action = "rebuild" }
                                .WithCount(AttestedAdditionsList, attested.Count)
                                .AddList(AttestedAdditionsList, attested, a => a.ToString())
                        ]
                    };
                case GrammarFormsRebuildStatus.Busy:
                    throw new InvalidOperationException("Another grammar forms rebuild is running.");
                default:
                    throw new InvalidOperationException(result.Error ?? "The rebuild failed.");
            }
        });

        if (job is null)
        {
            await ConflictAsync("Another seed or grammar forms job is already running.", ct);

            return;
        }

        await Send.ResponseAsync(new StartGrammarFormsRebuildResponse { Job = job }, StatusCodes.Status202Accepted, ct);
    }

    private async Task ConflictAsync(string message, CancellationToken ct)
    {
        AddError(message);
        await Send.ErrorsAsync(StatusCodes.Status409Conflict, ct);
    }
}
