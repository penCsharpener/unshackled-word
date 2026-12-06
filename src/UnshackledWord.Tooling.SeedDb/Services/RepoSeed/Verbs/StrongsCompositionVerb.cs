using UnshackledWord.Seeding.Derived;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>strongs-composition [--dry-run] [--examples N]</c> (roadmap 0034.7): the same code as the setup step <c>strongs-composition</c>. It builds the text pre-fill from
/// <c>StepStrongsLexicon</c> and <c>StrongsDictionary</c> and replaces only the confirmed <c>text-parse</c> rows (never a higher source). <c>--dry-run</c> writes
/// nothing and logs the diff to the stored rows: added, changed and removed keys, protected keys, counts by report category and skipped examples (N per reason, default 5).
/// Exit codes: 0 done, 1 failed, 2 usage.
/// </summary>
public sealed class StrongsCompositionVerb : ISeedVerb
{
    private const int KeyListLimit = 20;

    private readonly StrongsCompositionRunner _runner;
    private readonly ILogger<StrongsCompositionVerb> _logger;

    public StrongsCompositionVerb(StrongsCompositionRunner runner, ILogger<StrongsCompositionVerb> logger)
    {
        _runner = runner;
        _logger = logger;
    }

    public string Name => "strongs-composition";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var examples = 5;
        if (arguments.Get("--examples") is { } text && (!int.TryParse(text, out examples) || examples < 0))
        {
            _logger.LogError("Usage: strongs-composition [--dry-run] [--examples N]");
            return 2;
        }

        try
        {
            var result = await _runner.RunAsync(arguments.Has("--dry-run"), token);
            var diff = result.Diff;
            var report = result.Report;
            _logger.LogInformation("strongs-composition {Mode}: {Lexicon} lexicon and {Dictionary} dictionary entries; builder: {Links} links, {Checks} checks, {Pairs} pairs",
                result.DryRun ? "dry run (nothing written)" : "written", result.LexiconEntries, result.DictionaryEntries, result.BuilderLinks, result.BuilderChecks, diff.PairsToInsert.Count + diff.PairsAlreadyPresent);
            _logger.LogInformation("Diff: {Added} added, {Changed} changed, {Removed} removed, {Unchanged} unchanged, {Protected} kept (higher source); pairs +{PairsAdded} -{PairsRemoved}, {PairsPresent} present, {PairsUnmapped} unmapped",
                diff.Added.Count, diff.Changed.Count, diff.Removed.Count, diff.Unchanged, diff.ProtectedKeys.Count, diff.PairsToInsert.Count, diff.PairsToDelete.Count, diff.PairsAlreadyPresent, diff.PairsUnmapped);
            LogKeys("added", diff.Added);
            LogKeys("changed", diff.Changed);
            LogKeys("removed", diff.Removed);
            LogKeys("kept (higher source)", diff.ProtectedKeys);
            LogCounts("Keys by origin", report.KeysByOrigin);
            LogCounts("Links by kind", report.LinksByKind);
            LogCounts("Checks by outcome", report.ChecksByOutcome);
            LogCounts("Skipped by reason", report.SkippedByReason);
            _logger.LogInformation("Source 1 and 2 disagree on {Count} keys (source 1 wins)", report.Disagreements.Count);
            foreach (var skipped in result.SkippedExamples(examples))
            {
                _logger.LogInformation("skipped {Reason} {Key} ({Origin}): {Detail}", skipped.Reason, skipped.Key, skipped.Origin, skipped.Detail);
            }

            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "strongs-composition failed");
            return 1;
        }
    }

    private void LogKeys(string label, List<string> keys)
    {
        if (keys.Count > 0)
        {
            _logger.LogInformation("{Label}: {Keys}{More}", label, string.Join(", ", keys.Take(KeyListLimit)), keys.Count > KeyListLimit ? $" … (+{keys.Count - KeyListLimit})" : "");
        }
    }

    private void LogCounts(string label, Dictionary<string, int> counts)
        => _logger.LogInformation("{Label}: {Counts}", label, string.Join(", ", counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}")));
}
