namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>Data access of the forms rebuild (roadmap 0037.1): sources, the run rows of <c>LemmaFormRebuilds</c> and the atomic replace.</summary>
public interface IGrammarFormsRepository
{
    /// <summary>Session-level advisory lock that allows one rebuild at a time; null when another rebuild holds it. Dispose releases it.</summary>
    Task<IAsyncDisposable?> TryAcquireRebuildLockAsync(CancellationToken token = default);

    /// <summary>Marks run rows that never finished (process killed) as failed; returns how many.</summary>
    Task<int> FailInterruptedRunsAsync(CancellationToken token = default);

    Task<int> CreateRunAsync(string scope, string? lemmaKey, CancellationToken token = default);

    /// <summary>Distinct (Strong's, lemma, code, spelling) of the Greek NT words with their counts.</summary>
    Task<IReadOnlyList<GreekWordFormSource>> GetGreekNtFormsAsync(CancellationToken token = default);

    /// <summary>Transliteration and gloss per disambiguated Strong's number of the Greek NT words.</summary>
    Task<IReadOnlyList<LemmaLexiconEntry>> GetGreekLexiconAsync(CancellationToken token = default);

    /// <summary>
    /// In one transaction: deletes the groups of <paramref name="language"/> (their forms cascade), inserts <paramref name="build"/> and marks
    /// the run finished with its counts.
    /// </summary>
    Task ReplaceAsync(int runId, string language, GrammarFormsBuild build, CancellationToken token = default);

    Task MarkFailedAsync(int runId, string error, CancellationToken token = default);
}
