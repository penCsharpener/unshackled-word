using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.Composition;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>composition-seed export|import [--dry-run] [--dir DIR]</c> (roadmap 0034.4): the confirmed word composition (checks and links, keyed by Strong's key) to or from
/// <c>assets/seed/composition</c> (or DIR/composition), the same code as the setup step. <c>import</c> merges; <c>--dry-run</c> reports what would change and rolls back.
/// Exit codes: 0 done, 1 failed, 2 usage.
/// </summary>
public sealed class CompositionSeedVerb : ISeedVerb
{
    private readonly CompositionSeedService _service;
    private readonly ILogger<CompositionSeedVerb> _logger;

    public CompositionSeedVerb(CompositionSeedService service, ILogger<CompositionSeedVerb> logger)
    {
        _service = service;
        _logger = logger;
    }

    public string Name => "composition-seed";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var action = arguments.Has("export") ? "export" : arguments.Has("import") ? "import" : null;
        if (action is null)
        {
            _logger.LogError("Usage: composition-seed export|import [--dry-run] [--dir DIR]");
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
            _logger.LogInformation("composition-seed {Action}: {Counts}", report.Action, string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "composition-seed {Action} failed", action);
            return 1;
        }
    }
}
