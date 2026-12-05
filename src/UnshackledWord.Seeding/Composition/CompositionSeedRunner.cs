using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.Composition;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Composition;

/// <summary>
/// Applies <c>assets/seed/composition/checks.csv</c> and <c>links.csv</c> (roadmap 0034.4; the files may be empty, then there is nothing to import). The import is
/// idempotent: a second run changes no row, a local <c>human</c> set is kept against a seed set of another source. Later updates come through the maintainer menu "Importe".
/// The logic lives in <see cref="CompositionSeedService.ImportAsync(bool, SeedLayout?, IProgress{string}?, CancellationToken)"/>.
/// </summary>
public sealed class CompositionSeedRunner : IRunner
{
    private readonly CompositionSeedService _service;
    private readonly ILogger<CompositionSeedRunner> _logger;

    public CompositionSeedRunner(CompositionSeedService service, ILogger<CompositionSeedRunner> logger)
    {
        _service = service;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var report = await _service.ImportAsync(dryRun: false, layout: null, progress: null, token);

        if (report.Skipped)
        {
            _logger.LogInformation("Composition seed skipped: {Reason}", report.Reason);

            return;
        }

        _logger.LogInformation("Composition seed applied: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
    }
}
