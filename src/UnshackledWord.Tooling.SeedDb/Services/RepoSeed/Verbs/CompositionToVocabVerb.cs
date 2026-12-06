using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>composition-to-vocab [--dry-run] [--examples N]</c> (roadmap 0034.11): the same code as the maintainer button "In Vokabelwurzeln übertragen" (<see cref="CompositionVocabWriteBack"/>).
/// Fills or corrects the vocab root of a main key from its confirmed composition set; never touches a manual root, replaces a different root only for a human set, lists the rest as conflicts;
/// idempotent. <c>--dry-run</c> writes nothing. Logs the counts and N examples per action (default 5). The change rows have no user (CLI).
/// Exit codes: 0 done, 1 failed, 2 usage.
/// </summary>
public sealed class CompositionToVocabVerb : ISeedVerb
{
    private readonly CompositionVocabWriteBack _writeBack;
    private readonly ILogger<CompositionToVocabVerb> _logger;

    public CompositionToVocabVerb(CompositionVocabWriteBack writeBack, ILogger<CompositionToVocabVerb> logger)
    {
        _writeBack = writeBack;
        _logger = logger;
    }

    public string Name => "composition-to-vocab";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var examples = 5;

        if (arguments.Get("--examples") is { } text && (!int.TryParse(text, out examples) || examples < 0))
        {
            _logger.LogError("Usage: composition-to-vocab [--dry-run] [--examples N]");

            return 2;
        }

        try
        {
            var dryRun = arguments.Has("--dry-run");
            var report = await _writeBack.RunAsync(dryRun, null, null, token);

            _logger.LogInformation("composition-to-vocab {Mode}: {Counts}", dryRun ? "dry run (nothing written)" : "written", string.Join(", ", report.Counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}={c.Value}")));

            foreach (var (name, list) in report.Lists)
            {
                foreach (var row in list.Items.Select(CompositionVocabWriteBack.ParseRow).OfType<CompositionVocabWriteBack.WriteBackRow>().GroupBy(r => r.Reason).SelectMany(g => g.Take(examples)))
                {
                    _logger.LogInformation("{List} {Key} {Word} ({Source}): {Before} -> {After}{Reason}", name, row.Key, row.Word, row.Source, row.Before ?? "-", row.After ?? "-", row.Reason is null ? string.Empty : " | " + row.Reason);
                }
            }

            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "composition-to-vocab failed");

            return 1;
        }
    }
}
