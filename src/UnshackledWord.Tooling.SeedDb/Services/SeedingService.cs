using Microsoft.Extensions.Options;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Abstractions;
using UnshackledWord.Seeding.Catalog;

namespace UnshackledWord.Tooling.SeedDb.Services;

public sealed partial class SeedingService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SeedingService> _logger;

    // The run order is the seed catalog (UnshackledWord.Seeding); a local filter (SeedingService.local.cs) may narrow or replace it.
    private Type[] _runnerTypes = SeedCatalog.Steps.Select(s => s.Runner).OfType<Type>().ToArray();

    public SeedingService(IServiceScopeFactory scopeFactory, ILogger<SeedingService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task SeedDatabaseAsync(CancellationToken token = default)
    {
        using var scope = _scopeFactory.CreateScope();

        FilterSeedRunnerTypes();

        // optional catalog steps (MACULA, roadmap 0033.3) run in the CLI only when AppSettings:DatabaseSeeding:Macula:Enabled is true
        var includeOptional = scope.ServiceProvider.GetRequiredService<IOptions<AppSettings>>().Value.DatabaseSeeding.Macula.Enabled;
        var optionalTypes = SeedCatalog.Steps.Where(s => s.Optional).Select(s => s.Runner).OfType<Type>().ToHashSet();
        foreach (var runnerType in _runnerTypes.Where(t => includeOptional || !optionalTypes.Contains(t)))
        {
            _logger.LogInformation("Running seeding service: {RunnerType}", runnerType.Name);
            var runner = (IRunner)scope.ServiceProvider.GetRequiredService(runnerType);
            await runner.Run(token);
        }
    }

    /// <summary>
    /// method used for local selection of specific types in SeedingService.local.cs
    /// in this method you can override or filter _runnerTypes.
    /// However when you want to run the setup in docker then you need to comment out our devlopment version.
    /// Otherwise it will be compiled and included in the docker container.
    /// </summary>
    partial void FilterSeedRunnerTypes();
}
