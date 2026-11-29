namespace UnshackledWord.Application.Features.Macula;

/// <summary>Dapper access to <c>MaculaGreekTokens</c>/<c>MaculaHebrewTokens</c> and <c>MaculaImports</c> (migration 0061, roadmap 0033.3).</summary>
public interface IMaculaTokenRepository
{
    /// <summary>
    /// The commit the language was imported from, or null when it was never imported, its token table is empty or no token has a head yet (an import of 0033.3).
    /// <paramref name="language"/> is a <see cref="MaculaLanguages"/> value.
    /// </summary>
    Task<string?> GetImportedCommitAsync(string language, CancellationToken token = default);

    /// <summary>
    /// Replaces all tokens of the language and records the commit, in one transaction (the tables are rebuildable caches).
    /// Returns the number of tokens inserted.
    /// </summary>
    Task<int> ReplaceAsync(string language, string commit, IReadOnlyList<MaculaToken> tokens, CancellationToken token = default);

    /// <summary>The tokens of one book in text order, for the STEP alignment (roadmap 0033.4).</summary>
    Task<IReadOnlyList<MaculaAlignToken>> GetAlignmentTokensAsync(string language, int bibleBookId, CancellationToken token = default);

    /// <summary>The STEP words of one book in text order, chapter and verse in the counting of the language (Hebrew: AltChapter/AltVerse where STEP has them).</summary>
    Task<IReadOnlyList<StepAlignWord>> GetStepWordsAsync(string language, int bibleBookId, CancellationToken token = default);

    /// <summary>Writes <c>StepWordId</c> of the listed tokens (null clears it), touching only rows whose value changes; returns the rows changed.</summary>
    Task<int> SetStepWordIdsAsync(string language, IReadOnlyList<string> tokenIds, IReadOnlyList<int?> stepWordIds, CancellationToken token = default);

    /// <summary>True when the token table of the language has rows.</summary>
    Task<bool> HasTokensAsync(string language, CancellationToken token = default);
}
