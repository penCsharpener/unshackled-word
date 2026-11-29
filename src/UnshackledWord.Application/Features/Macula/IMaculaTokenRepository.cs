namespace UnshackledWord.Application.Features.Macula;

/// <summary>Dapper access to <c>MaculaGreekTokens</c>/<c>MaculaHebrewTokens</c> and <c>MaculaImports</c> (migration 0061, roadmap 0033.3).</summary>
public interface IMaculaTokenRepository
{
    /// <summary>
    /// The commit the language was imported from, or null when it was never imported or its token table is empty.
    /// <paramref name="language"/> is a <see cref="MaculaLanguages"/> value.
    /// </summary>
    Task<string?> GetImportedCommitAsync(string language, CancellationToken token = default);

    /// <summary>
    /// Replaces all tokens of the language and records the commit, in one transaction (the tables are rebuildable caches).
    /// Returns the number of tokens inserted.
    /// </summary>
    Task<int> ReplaceAsync(string language, string commit, IReadOnlyList<MaculaToken> tokens, CancellationToken token = default);
}
