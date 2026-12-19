using System.Diagnostics;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.GrammarSearch;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Rebuilds the derived forms tables of the Grammatik page (roadmap 0037.1 Greek NT, 0037.5 Hebrew/Aramaic): advisory lock, run row in
/// <c>LemmaFormRebuilds</c>, SQL group-by over <c>StepGreekWords</c> and <c>StepHebrewWords</c>, decoding through <see cref="IMorphologyCodeIndex"/>,
/// <see cref="GreekFormsBuilder"/>, <see cref="HebrewFormsBuilder"/>, then one transaction that replaces the Greek, Hebrew and Aramaic groups, copies the added forms in (0037.6b) and finishes the run row; added forms that became attested are listed. On an exception the run row
/// gets the error and the old rows stay. Used by the SeedDb verb <c>grammar-forms</c> (and the maintainer job of 0037.1f).
/// </summary>
public sealed class GrammarFormsRebuildService : IGrammarFormsRefresher
{
    public const string ScopeAll = "all";
    public const string ScopeLemma = "lemma";

    private readonly IGrammarFormsRepository _repository;
    private readonly IMorphologyCodeIndex _codes;
    private readonly ILogger<GrammarFormsRebuildService> _logger;

    public GrammarFormsRebuildService(IGrammarFormsRepository repository, IMorphologyCodeIndex codes, ILogger<GrammarFormsRebuildService> logger)
    {
        _repository = repository;
        _codes = codes;
        _logger = logger;
    }

    private void LogLanguage(int runId, string label, GrammarFormsBuild build, IReadOnlyDictionary<string, int>? groupsPerLanguage)
    {
        _logger.LogInformation("Grammar forms run {RunId} {Label}: {Groups} groups, {Rows} rows, {Skipped} words skipped {Reasons} {PerLanguage}",
            runId, label, build.Groups.Count, build.Forms.Count, build.SkippedWords,
            build.SkipReasons is { Count: > 0 } ? string.Join(", ", build.SkipReasons.Select(r => $"{r.Key}={r.Value}")) : "-",
            groupsPerLanguage is null ? string.Empty : string.Join(", ", groupsPerLanguage.Select(g => $"{g.Key}={g.Value}")));
    }

    public async Task<GrammarFormsRebuildResult> RebuildAsync(CancellationToken token = default)
    {
        await using var rebuildLock = await _repository.TryAcquireRebuildLockAsync(token);
        if (rebuildLock is null)
        {
            _logger.LogWarning("Grammar forms rebuild skipped: another rebuild is running");
            return new GrammarFormsRebuildResult(GrammarFormsRebuildStatus.Busy);
        }

        var interrupted = await _repository.FailInterruptedRunsAsync(token);
        if (interrupted > 0)
        {
            _logger.LogWarning("Grammar forms: marked {Count} interrupted run(s) as failed", interrupted);
        }

        var watch = Stopwatch.StartNew();
        var runId = await _repository.CreateRunAsync(ScopeAll, null, token);
        _logger.LogInformation("Grammar forms run {RunId} started (Greek NT and LXX, Hebrew/Aramaic OT)", runId);

        try
        {
            var sources = (await _repository.GetGreekNtFormsAsync(null, token)).Concat(await _repository.GetGreekLxxFormsAsync(null, token));
            var lexicon = (await _repository.GetGreekLexiconAsync(null, token)).ToDictionary(e => e.Strongs, StringComparer.Ordinal);
            var index = (await _codes.GetGreekAsync(token)).ToDictionary(e => e.Code, e => e.Keys, StringComparer.Ordinal);

            // The index is cached for 30 minutes; a code imported since then is decoded directly.
            var greek = GreekFormsBuilder.Build(sources, code => index.TryGetValue(code, out var keys) ? keys : GreekMorphologyDecoder.Decode(code), lexicon);

            var hebrewSources = await _repository.GetHebrewFormsAsync(token);
            var hebrewLexicon = (await _repository.GetHebrewLexiconAsync(token)).ToDictionary(e => e.Strongs, StringComparer.Ordinal);
            var hebrew = HebrewFormsBuilder.Build(hebrewSources, hebrewLexicon);

            LogLanguage(runId, "Greek", greek, null);
            LogLanguage(runId, "Hebrew/Aramaic", hebrew, hebrew.Groups.GroupBy(g => g.Language).ToDictionary(g => g.Key, g => g.Count()));

            var build = GrammarFormsBuild.Merge(greek, hebrew);

            await _repository.ReplaceAsync(runId, [LemmaLanguage.Greek, LemmaLanguage.Hebrew, LemmaLanguage.Aramaic], build, token);

            var durationMs = (int)watch.ElapsedMilliseconds;
            _logger.LogInformation("Grammar forms run {RunId} succeeded: {Groups} groups, {Rows} rows, {Skipped} words skipped, {Duration:F1} s",
                runId, build.Groups.Count, build.Forms.Count, build.SkippedWords, durationMs / 1000.0);
            if (build.SkippedCodes.Count > 0)
            {
                _logger.LogWarning("Grammar forms run {RunId}: codes without a paradigm group: {Codes}", runId, string.Join(", ", build.SkippedCodes));
            }

            // Added forms that the sources now attest stay (a maintainer removes them); the rebuild lists them.
            var attested = await _repository.GetAttestedAdditionsAsync(token);
            if (attested.Count > 0)
            {
                _logger.LogWarning("Grammar forms run {RunId}: {Count} added form(s) are now attested: {Additions}", runId, attested.Count, string.Join("; ", attested));
            }

            return new GrammarFormsRebuildResult(GrammarFormsRebuildStatus.Succeeded, runId, build.Groups.Count, build.Forms.Count, build.SkippedWords, durationMs,
                AttestedAdditions: attested);
        }
        catch (Exception e)
        {
            var durationMs = (int)watch.ElapsedMilliseconds;
            var error = e is OperationCanceledException ? "cancelled" : $"{e.GetType().Name}: {e.Message}";
            _logger.LogError(e, "Grammar forms run {RunId} failed after {Duration:F1} s; the previous rows stay", runId, durationMs / 1000.0);

            try
            {
                // Not the caller's token: a cancelled run must still be recorded as failed.
                await _repository.MarkFailedAsync(runId, error, CancellationToken.None);
            }
            catch (Exception markError)
            {
                _logger.LogError(markError, "Grammar forms run {RunId}: could not mark the run as failed", runId);
            }

            return new GrammarFormsRebuildResult(GrammarFormsRebuildStatus.Failed, runId, DurationMs: durationMs, Error: error);
        }
    }

    /// <summary>How long a per-lemma refresh waits for a running rebuild before it gives up (the run is then recorded as failed, so <c>status</c> stays stale).</summary>
    public static readonly TimeSpan RefreshLockWait = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Per-lemma refresh (roadmap 0037.6): recomputes only the Greek groups of the base numbers of <paramref name="strongs"/> (NT and LXX rows) in one transaction
    /// under the rebuild lock, with a run row of scope <c>lemma</c>. Never throws: a failure is logged and recorded in the run row (the old rows stay and
    /// <c>status</c> reports <c>stale</c>), because the tag write that triggered it has already been committed.
    /// </summary>
    public async Task RefreshGreekGroupsAsync(IEnumerable<string?> strongs, CancellationToken token = default)
    {
        var bases = strongs.Select(LemmaGroupKey.BaseOf).OfType<string>().Where(b => b[0] == 'G').Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (bases.Count == 0)
        {
            return;
        }

        var runId = 0;
        var watch = Stopwatch.StartNew();
        try
        {
            await using var rebuildLock = await AcquireWithWaitAsync(token);
            if (rebuildLock is null)
            {
                _logger.LogWarning("Grammar forms refresh of {Bases} skipped: a rebuild held the lock for {Seconds:F0} s; the next rebuild picks the change up",
                    string.Join(", ", bases), RefreshLockWait.TotalSeconds);
                await RecordSkippedAsync(bases, token);

                return;
            }

            await _repository.FailInterruptedRunsAsync(token);
            var key = string.Join(",", bases);
            runId = await _repository.CreateRunAsync(ScopeLemma, key.Length <= 120 ? key : key[..120], token);

            var candidates = StrongsCandidates(bases);
            var sources = (await _repository.GetGreekNtFormsAsync(candidates, token)).Concat(await _repository.GetGreekLxxFormsAsync(candidates, token));
            var lexicon = (await _repository.GetGreekLexiconAsync(candidates, token)).ToDictionary(e => e.Strongs, StringComparer.Ordinal);
            var index = (await _codes.GetGreekAsync(token)).ToDictionary(e => e.Code, e => e.Keys, StringComparer.Ordinal);
            var build = GreekFormsBuilder.Build(sources, code => index.TryGetValue(code, out var keys) ? keys : GreekMorphologyDecoder.Decode(code), lexicon);

            await _repository.ReplaceGreekGroupsAsync(runId, bases, build, token);
            _logger.LogInformation("Grammar forms run {RunId} (lemma {Bases}): {Groups} groups, {Rows} rows, {Duration} ms", runId, key, build.Groups.Count, build.Forms.Count,
                watch.ElapsedMilliseconds);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Grammar forms refresh of {Bases} failed; the previous rows stay and the status is stale", string.Join(", ", bases));
            if (runId != 0)
            {
                try
                {
                    await _repository.MarkFailedAsync(runId, $"{e.GetType().Name}: {e.Message}", CancellationToken.None);
                }
                catch (Exception markError)
                {
                    _logger.LogError(markError, "Grammar forms run {RunId}: could not mark the refresh as failed", runId);
                }
            }
        }
    }

    private async Task<IAsyncDisposable?> AcquireWithWaitAsync(CancellationToken token)
    {
        var deadline = DateTime.UtcNow + RefreshLockWait;
        while (true)
        {
            var held = await _repository.TryAcquireRebuildLockAsync(token);
            if (held is not null || DateTime.UtcNow >= deadline)
            {
                return held;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), token);
        }
    }

    /// <summary>Records a refresh that could not run as a failed lemma run, so <c>status</c> stays stale until the next full rebuild.</summary>
    private async Task RecordSkippedAsync(IReadOnlyList<string> bases, CancellationToken token)
    {
        var key = string.Join(",", bases);
        var runId = await _repository.CreateRunAsync(ScopeLemma, key.Length <= 120 ? key : key[..120], token);
        await _repository.MarkFailedAsync(runId, "skipped: a rebuild held the lock", CancellationToken.None);
    }

    /// <summary>The Strong's strings STEP and the LXX tags use for these base numbers: the base itself and the base with a letter (<c>G3089</c>, <c>G3089A</c> … <c>G3089Z</c>).</summary>
    public static IReadOnlyList<string> StrongsCandidates(IEnumerable<string> bases) =>
        [.. bases.SelectMany(b => new[] { b }.Concat(Enumerable.Range('A', 26).Select(c => b + (char)c))).Distinct(StringComparer.Ordinal)];
}
