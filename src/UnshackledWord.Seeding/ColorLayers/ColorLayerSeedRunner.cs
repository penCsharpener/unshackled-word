using UnshackledWord.Infrastructure.Seed.ColorLayers;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.ColorLayers;

/// <summary>
/// Setup step <c>color-layers-seed</c> (roadmap 0044.11): applies the colour layers of <c>assets/seed/color-layers</c> after the texts and the word links. The
/// files may be missing or hold only their header; the import is idempotent. The logic lives in <see cref="ColorLayerSeedService"/>.
/// </summary>
public sealed class ColorLayerSeedRunner : IRunner
{
    private readonly ColorLayerSeedService _service;
    private readonly ILogger<ColorLayerSeedRunner> _logger;

    public ColorLayerSeedRunner(ColorLayerSeedService service, ILogger<ColorLayerSeedRunner> logger)
    {
        _service = service;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var report = await _service.ImportAsync(dryRun: false, layout: null, progress: null, token);

        if (report.Skipped)
        {
            _logger.LogInformation("Colour layer seed skipped: {Reason}", report.Reason);

            return;
        }

        _logger.LogInformation("Colour layer seed applied: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
    }
}
