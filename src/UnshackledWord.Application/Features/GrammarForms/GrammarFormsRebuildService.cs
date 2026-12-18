using System.Diagnostics;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.GrammarSearch;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Rebuilds the derived forms tables of the Grammatik page (roadmap 0037.1, Greek NT only so far): advisory lock, run row in
/// <c>LemmaFormRebuilds</c>, SQL group-by over <c>StepGreekWords</c>, decoding through <see cref="IMorphologyCodeIndex"/>,
/// <see cref="GreekFormsBuilder"/>, then one transaction that replaces the Greek groups and finishes the run row. On an exception the run row
/// gets the error and the old rows stay. Used by the SeedDb verb <c>grammar-forms</c> (and the maintainer job of 0037.1f).
/// </summary>
public sealed class GrammarFormsRebuildService
{
    public const string ScopeAll = "all";

    private readonly IGrammarFormsRepository _repository;
    private readonly IMorphologyCodeIndex _codes;
    private readonly ILogger<GrammarFormsRebuildService> _logger;

    public GrammarFormsRebuildService(IGrammarFormsRepository repository, IMorphologyCodeIndex codes, ILogger<GrammarFormsRebuildService> logger)
    {
        _repository = repository;
        _codes = codes;
        _logger = logger;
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
        _logger.LogInformation("Grammar forms run {RunId} started (Greek NT)", runId);

        try
        {
            var sources = await _repository.GetGreekNtFormsAsync(token);
            var lexicon = (await _repository.GetGreekLexiconAsync(token)).ToDictionary(e => e.Strongs, StringComparer.Ordinal);
            var index = (await _codes.GetGreekAsync(token)).ToDictionary(e => e.Code, e => e.Keys, StringComparer.Ordinal);

            // The index is cached for 30 minutes; a code imported since then is decoded directly.
            var build = GreekFormsBuilder.Build(sources, code => index.TryGetValue(code, out var keys) ? keys : GreekMorphologyDecoder.Decode(code), lexicon);

            await _repository.ReplaceAsync(runId, LemmaLanguage.Greek, build, token);

            var durationMs = (int)watch.ElapsedMilliseconds;
            _logger.LogInformation("Grammar forms run {RunId} succeeded: {Groups} groups, {Rows} rows, {Skipped} words skipped, {Duration:F1} s",
                runId, build.Groups.Count, build.Forms.Count, build.SkippedWords, durationMs / 1000.0);
            if (build.SkippedCodes.Count > 0)
            {
                _logger.LogWarning("Grammar forms run {RunId}: codes without a paradigm group: {Codes}", runId, string.Join(", ", build.SkippedCodes));
            }

            return new GrammarFormsRebuildResult(GrammarFormsRebuildStatus.Succeeded, runId, build.Groups.Count, build.Forms.Count, build.SkippedWords, durationMs);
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
}
