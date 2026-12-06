using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.StrongsGerman;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.StrongsGerman;

/// <summary>
/// Applies <c>assets/seed/strongs-german/texts.csv</c> (roadmap 0036; the file may be missing or empty, then there is nothing to import). The import is idempotent:
/// a second run changes no row, a local <c>human</c> text is kept against an <c>ai</c> seed text, a proposal never replaces an approved text. Later updates come
/// through the maintainer menu "Importe". The logic lives in <see cref="StrongsGermanSeedService.ImportAsync(bool, Infrastructure.Seed.SeedLayout?, IProgress{string}?, CancellationToken)"/>.
/// </summary>
public sealed class StrongsGermanSeedRunner : IRunner
{
    private readonly StrongsGermanSeedService _service;
    private readonly ILogger<StrongsGermanSeedRunner> _logger;

    public StrongsGermanSeedRunner(StrongsGermanSeedService service, ILogger<StrongsGermanSeedRunner> logger)
    {
        _service = service;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var report = await _service.ImportAsync(dryRun: false, layout: null, progress: null, token);

        if (report.Skipped)
        {
            _logger.LogInformation("German Strong's texts seed skipped: {Reason}", report.Reason);

            return;
        }

        _logger.LogInformation("German Strong's texts seed applied: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
    }
}
