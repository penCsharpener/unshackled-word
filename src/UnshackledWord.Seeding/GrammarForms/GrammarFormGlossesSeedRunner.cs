using UnshackledWord.Infrastructure.Seed.GrammarForms;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.GrammarForms;

/// <summary>
/// Applies <c>assets/seed/grammar/form-glosses.csv</c> (roadmap 0037.8; the file may be missing or empty, then there is nothing to import). The import is idempotent and never replaces a confirmed human gloss. Later updates come through the
/// maintainer menu "Importe". The logic lives in <see cref="GrammarFormGlossesSeedService"/>.
/// </summary>
public sealed class GrammarFormGlossesSeedRunner : IRunner
{
    private readonly GrammarFormGlossesSeedService _service;
    private readonly ILogger<GrammarFormGlossesSeedRunner> _logger;

    public GrammarFormGlossesSeedRunner(GrammarFormGlossesSeedService service, ILogger<GrammarFormGlossesSeedRunner> logger)
    {
        _service = service;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var report = await _service.ImportAsync(dryRun: false, layout: null, progress: null, token);

        if (report.Skipped)
        {
            _logger.LogInformation("Added forms seed skipped: {Reason}", report.Reason);

            return;
        }

        _logger.LogInformation("Added forms seed applied: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
    }
}
