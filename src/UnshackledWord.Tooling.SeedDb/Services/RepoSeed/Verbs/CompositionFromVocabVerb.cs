using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>composition-from-vocab [--dry-run] [--examples N]</c> (roadmap 0034.10): the same code as the maintainer button "Aus Vokabelwurzeln übernehmen" (<see cref="VocabCompositionSync"/>).
/// Translates the certain vocab roots and prefixes into composition sets with source <c>vocab</c>; never replaces a human or confirmed AI set; idempotent. <c>--dry-run</c> writes
/// nothing and logs the counts, the disagreements with the text parse and N skipped examples per reason (default 5).
/// Exit codes: 0 done, 1 failed, 2 usage.
/// </summary>
public sealed class CompositionFromVocabVerb : ISeedVerb
{
    private readonly VocabCompositionSync _sync;
    private readonly ILogger<CompositionFromVocabVerb> _logger;

    public CompositionFromVocabVerb(VocabCompositionSync sync, ILogger<CompositionFromVocabVerb> logger)
    {
        _sync = sync;
        _logger = logger;
    }

    public string Name => "composition-from-vocab";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var examples = 5;

        if (arguments.Get("--examples") is { } text && (!int.TryParse(text, out examples) || examples < 0))
        {
            _logger.LogError("Usage: composition-from-vocab [--dry-run] [--examples N]");

            return 2;
        }

        try
        {
            var dryRun = arguments.Has("--dry-run");
            var report = await _sync.RunAsync(dryRun, null, token);

            _logger.LogInformation("composition-from-vocab {Mode}: {Counts}", dryRun ? "dry run (nothing written)" : "written", string.Join(", ", report.Counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}={c.Value}")));

            foreach (var item in report.Lists["disagreements"].Items.Take(examples))
            {
                _logger.LogInformation("disagrees {Item}", item);
            }

            foreach (var item in report.Lists["skippedRows"].Items.GroupBy(i => i[(i.IndexOf(": ", StringComparison.Ordinal) + 2)..]).SelectMany(g => g.Take(examples)))
            {
                _logger.LogInformation("skipped {Item}", item);
            }

            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "composition-from-vocab failed");

            return 1;
        }
    }
}
