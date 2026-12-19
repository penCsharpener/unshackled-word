using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.GrammarForms;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>grammar-glosses-seed export|import [--dry-run] [--dir DIR]</c> (roadmap 0037.8): the form glosses of the Grammatik page (keyed by lemma key, code, suffix and form key)
/// to or from <c>assets/seed/grammar/form-glosses.csv</c> (or DIR/grammar), the same code as the setup step. <c>import</c> merges; <c>--dry-run</c> reports what would change and rolls back.
/// Exit codes: 0 done, 1 failed, 2 usage.
/// </summary>
public sealed class GrammarGlossesSeedVerb : ISeedVerb
{
    private readonly GrammarFormGlossesSeedService _service;
    private readonly ILogger<GrammarGlossesSeedVerb> _logger;

    public GrammarGlossesSeedVerb(GrammarFormGlossesSeedService service, ILogger<GrammarGlossesSeedVerb> logger)
    {
        _service = service;
        _logger = logger;
    }

    public string Name => "grammar-glosses-seed";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var action = arguments.Has("export") ? "export" : arguments.Has("import") ? "import" : null;
        if (action is null)
        {
            _logger.LogError("Usage: grammar-glosses-seed export|import [--dry-run] [--dir DIR]");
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
            _logger.LogInformation("grammar-glosses-seed {Action}: {Counts}", report.Action, string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "grammar-glosses-seed {Action} failed", action);
            return 1;
        }
    }
}
