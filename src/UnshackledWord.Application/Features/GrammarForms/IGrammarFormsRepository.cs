namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>Data access of the forms rebuild (roadmap 0037.1): sources, the run rows of <c>LemmaFormRebuilds</c> and the atomic replace.</summary>
public interface IGrammarFormsRepository
{
    /// <summary>Session-level advisory lock that allows one rebuild at a time; null when another rebuild holds it. Dispose releases it.</summary>
    Task<IAsyncDisposable?> TryAcquireRebuildLockAsync(CancellationToken token = default);

    /// <summary>Marks run rows that never finished (process killed) as failed; returns how many.</summary>
    Task<int> FailInterruptedRunsAsync(CancellationToken token = default);

    Task<int> CreateRunAsync(string scope, string? lemmaKey, CancellationToken token = default);

    /// <summary>Distinct (Strong's, lemma, code, spelling) of the Greek NT words with their counts; only these Strong's strings when <paramref name="strongs"/> is given.</summary>
    Task<IReadOnlyList<GreekWordFormSource>> GetGreekNtFormsAsync(IReadOnlyCollection<string>? strongs = null, CancellationToken token = default);

    /// <summary>Distinct (Strong's, lemma, code, spelling, tag status) of the LXX words with a tag (<c>Corpus = lxx</c>) with their counts; only these Strong's strings when <paramref name="strongs"/> is given.</summary>
    Task<IReadOnlyList<GreekWordFormSource>> GetGreekLxxFormsAsync(IReadOnlyCollection<string>? strongs = null, CancellationToken token = default);

    /// <summary>Transliteration and gloss per disambiguated Strong's number of the Greek NT words and the LXX tags; only these Strong's strings when <paramref name="strongs"/> is given.</summary>
    Task<IReadOnlyList<LemmaLexiconEntry>> GetGreekLexiconAsync(IReadOnlyCollection<string>? strongs = null, CancellationToken token = default);

    /// <summary>Distinct (Strong's string, grammar, normalised text) of the Hebrew/Aramaic words with their counts.</summary>
    Task<IReadOnlyList<HebrewWordFormSource>> GetHebrewFormsAsync(CancellationToken token = default);

    /// <summary>Lemma, transliteration and gloss per disambiguated Hebrew/Aramaic Strong's number.</summary>
    Task<IReadOnlyList<HebrewLexiconEntry>> GetHebrewLexiconAsync(CancellationToken token = default);

    /// <summary>
    /// In one transaction: deletes the groups of <paramref name="languages"/> (their forms cascade), inserts <paramref name="build"/> (each group
    /// carries its own language) and marks the run finished with its counts.
    /// </summary>
    Task ReplaceAsync(int runId, IReadOnlyCollection<string> languages, GrammarFormsBuild build, CancellationToken token = default);

    /// <summary>Per-lemma refresh: in one transaction deletes the Greek groups of these base numbers (<c>G3089</c>), inserts <paramref name="build"/> and finishes the run row.</summary>
    Task ReplaceGreekGroupsAsync(int runId, IReadOnlyCollection<string> baseStrongs, GrammarFormsBuild build, CancellationToken token = default);

    /// <summary>True when an LXX tag changed after the newest successful run, or a per-lemma refresh failed after the last full rebuild.</summary>
    Task<bool> IsLxxStaleAsync(CancellationToken token = default);

    Task MarkFailedAsync(int runId, string error, CancellationToken token = default);

    /// <summary>True while any session holds the rebuild lock (reads <c>pg_locks</c> only, never takes the lock).</summary>
    Task<bool> IsRebuildLockHeldAsync(CancellationToken token = default);

    /// <summary>The newest run rows, newest first.</summary>
    Task<IReadOnlyList<GrammarFormsRunRow>> GetRecentRunsAsync(int take, CancellationToken token = default);

    /// <summary>Added forms (0037.6b) whose code, suffix and form key are now attested in their group; the rebuild lists them, a maintainer decides.</summary>
    Task<IReadOnlyList<AttestedAddition>> GetAttestedAdditionsAsync(CancellationToken token = default);

    /// <summary>Number of <c>LemmaForms</c> rows per corpus and status, and the number of groups.</summary>
    Task<GrammarFormsCounts> GetCountsAsync(CancellationToken token = default);
}

/// <summary>One row of <c>LemmaFormRebuilds</c>.</summary>
public sealed record GrammarFormsRunRow(int Id, string Scope, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, int? Groups, int? Rows, int? Skipped, string? Error);

/// <summary>Row counts of the forms tables.</summary>
public sealed record GrammarFormsCounts(int Groups, IReadOnlyList<GrammarFormsCorpusCount> Corpora);

public sealed record GrammarFormsCorpusCount(string Corpus, string Status, int Rows);
