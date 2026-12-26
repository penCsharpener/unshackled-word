using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.Speakers;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>speaker-tags-seed export|import [--dry-run] [--dir DIR]</c> (roadmap 0041.9): our own speaker tags, run items and app speakers to or from
/// <c>assets/seed/speakers</c> (or DIR/speakers), the same code as the setup step. <c>import</c> merges; <c>--dry-run</c> reports what would change and rolls back.
/// Exit codes: 0 done, 1 failed, 2 usage.
/// </summary>
public sealed class SpeakerTagSeedVerb : ISeedVerb
{
    private readonly SpeakerTagSeedService _service;
    private readonly ILogger<SpeakerTagSeedVerb> _logger;

    public SpeakerTagSeedVerb(SpeakerTagSeedService service, ILogger<SpeakerTagSeedVerb> logger)
    {
        _service = service;
        _logger = logger;
    }

    public string Name => "speaker-tags-seed";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var action = arguments.Has("export") ? "export" : arguments.Has("import") ? "import" : null;
        if (action is null)
        {
            _logger.LogError("Usage: speaker-tags-seed export|import [--dry-run] [--dir DIR]");
            return 2;
        }

        try
        {
            var dir = arguments.Get("--dir");
            var layout = dir is null ? _service.CreateRepoLayout() : new SeedLayout(new Infrastructure.Services.FileService(), new Domain.Models.Settings.DatabaseSeedSettings(), dir);
            var progress = new Progress<string>(line => _logger.LogInformation("{Line}", line));
            var report = action == "export"
                ? await _service.ExportAsync(layout, progress, token)
                : await _service.ImportAsync(arguments.Has("--dry-run"), layout, progress, token);
            _logger.LogInformation("speaker-tags-seed {Action}: {Counts}", report.Action, string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "speaker-tags-seed {Action} failed", action);
            return 1;
        }
    }
}
