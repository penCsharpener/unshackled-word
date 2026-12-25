using UnshackledWord.Infrastructure.Seed.Speakers;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>Setup step <c>speakers</c> (roadmap 0041.2): applies <c>assets/seed/speakers</c>; idempotent, names the files no longer hold are only reported.</summary>
public sealed class SpeakerSeedRunner : IRunner
{
    private readonly SpeakerSeedService _service;
    private readonly ILogger<SpeakerSeedRunner> _logger;

    public SpeakerSeedRunner(SpeakerSeedService service, ILogger<SpeakerSeedRunner> logger)
    {
        _service = service;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var report = await _service.ImportAsync(layout: null, token);

        if (report.Skipped)
        {
            _logger.LogWarning("Speaker seed skipped: {Reason}", report.Reason);

            return;
        }

        _logger.LogInformation("Speaker seed applied: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));

        foreach (var (name, list) in report.Lists.Where(l => l.Value.Total > 0))
        {
            _logger.LogWarning("Speaker seed, kept {Name} ({Total}): {Items}", name, list.Total, string.Join("; ", list.Items));
        }
    }
}
