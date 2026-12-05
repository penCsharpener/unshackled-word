namespace UnshackledWord.Application.Features.Composition;

/// <summary>One entry of the Strong's dictionaries of Open Scriptures (roadmap 0034.5). <see cref="Key"/> is normalised like <c>StepStrongsLexicon.StrongsKey</c>.</summary>
public sealed record StrongsDictionaryEntry(string Key, string Lemma, string? Translit, string? Derivation, string? StrongsDef, string? KjvDef);

/// <summary>Access to <c>StrongsDictionary</c>, the download cache of the Strong's dictionaries (roadmap 0034.5).</summary>
public interface IStrongsDictionaryRepository
{
    /// <summary>The commit the table was filled from, or null when the table is empty.</summary>
    Task<string?> GetImportedCommitAsync(CancellationToken token = default);

    /// <summary>Replaces all rows by <paramref name="entries"/> (stamped with <paramref name="commit"/>) in one transaction; returns the number of rows inserted.</summary>
    Task<int> ReplaceAsync(string commit, IReadOnlyList<StrongsDictionaryEntry> entries, CancellationToken token = default);
}
