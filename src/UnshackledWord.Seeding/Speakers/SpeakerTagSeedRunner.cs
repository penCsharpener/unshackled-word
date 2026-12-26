using UnshackledWord.Infrastructure.Seed.Speakers;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>
/// Setup step <c>speaker-tags-seed</c> (roadmap 0041.9): applies our own speaker layer of <c>assets/seed/speakers</c> after the speaker list and source. The
/// files may be missing or hold only their header; the import is idempotent. The logic lives in <see cref="SpeakerTagSeedService"/>.
/// </summary>
public sealed class SpeakerTagSeedRunner : IRunner
{
    private readonly SpeakerTagSeedService _service;
    private readonly ILogger<SpeakerTagSeedRunner> _logger;

    public SpeakerTagSeedRunner(SpeakerTagSeedService service, ILogger<SpeakerTagSeedRunner> logger)
    {
        _service = service;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var report = await _service.ImportAsync(dryRun: false, layout: null, progress: null, token);

        if (report.Skipped)
        {
            _logger.LogInformation("Speaker tag seed skipped: {Reason}", report.Reason);

            return;
        }

        _logger.LogInformation("Speaker tag seed applied: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
    }
}
