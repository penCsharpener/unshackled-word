using UnshackledWord.Infrastructure.Seed.PrintLayouts;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.PrintLayouts;

/// <summary>
/// Applies <c>assets/seed/print-layouts</c> (roadmap 0040.14), only while <c>PrintLayouts</c> is empty (a fresh database); the logic lives in
/// <see cref="PrintLayoutSeedService.ApplyInitialSeedAsync(CancellationToken)"/>.
/// </summary>
public sealed class PrintLayoutSeedRunner : IRunner
{
    private readonly PrintLayoutSeedService _service;
    private readonly ILogger<PrintLayoutSeedRunner> _logger;

    public PrintLayoutSeedRunner(PrintLayoutSeedService service, ILogger<PrintLayoutSeedRunner> logger)
    {
        _service = service;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var report = await _service.ApplyInitialSeedAsync(token);

        if (report.Skipped)
        {
            _logger.LogInformation("Printed edition seed skipped: {Reason}", report.Reason);
            return;
        }

        _logger.LogInformation("Printed edition seed applied: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
    }
}
