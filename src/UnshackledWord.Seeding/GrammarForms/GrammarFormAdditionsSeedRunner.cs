using UnshackledWord.Infrastructure.Seed.GrammarForms;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.GrammarForms;

/// <summary>
/// Applies <c>assets/seed/grammar/form-additions.csv</c> (roadmap 0037.6b; the file may be missing or empty, then there is nothing to import). The import is idempotent
/// and keeps local additions; the <c>added</c> rows of existing lemma groups are refreshed, later groups get them with the next rebuild. Later updates come through the
/// maintainer menu "Importe". The logic lives in <see cref="GrammarFormAdditionsSeedService"/>.
/// </summary>
public sealed class GrammarFormAdditionsSeedRunner : IRunner
{
    private readonly GrammarFormAdditionsSeedService _service;
    private readonly ILogger<GrammarFormAdditionsSeedRunner> _logger;

    public GrammarFormAdditionsSeedRunner(GrammarFormAdditionsSeedService service, ILogger<GrammarFormAdditionsSeedRunner> logger)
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
