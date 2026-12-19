namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Table <c>LemmaFormAdditions</c> (roadmap 0037.6b). Every write runs in one transaction with the refresh of the group's <c>added</c> rows in <c>LemmaForms</c>
/// and an admin log entry (before/after).
/// </summary>
public interface IGrammarFormAdditionRepository
{
    /// <summary>The additions of one lemma group, or of all groups when <paramref name="lemmaKey"/> is null; ordered by lemma key, code, suffix, form key.</summary>
    Task<IReadOnlyList<GrammarFormAddition>> ListAsync(string? lemmaKey, CancellationToken token = default);

    Task<GrammarFormAddition?> GetAsync(int id, CancellationToken token = default);

    /// <summary>Occurrences of the attested <c>LemmaForms</c> rows of the group with this code, suffix and form key (confirmed rows of every corpus but <c>added</c>; a proposed LXX tag does not attest); 0 when there is none.</summary>
    Task<int> CountAttestedAsync(int groupId, string code, string suffix, string formKey, CancellationToken token = default);

    /// <summary>The addition with the same lemma key, code, suffix and form key, except <paramref name="exceptId"/>; null when there is none.</summary>
    Task<GrammarFormAddition?> FindDuplicateAsync(string lemmaKey, string code, string suffix, string formKey, int? exceptId, CancellationToken token = default);

    /// <summary>Inserts the addition; a non-empty <paramref name="gloss"/> is stored in the same transaction as the confirmed human German gloss of its code (roadmap 0037.8).</summary>
    Task<GrammarFormAddition> InsertAsync(string lemmaKey, GrammarFormAdditionCandidate candidate, string source, int actorUserId, string? gloss, CancellationToken token = default);

    Task<GrammarFormAddition> UpdateAsync(GrammarFormAddition before, GrammarFormAdditionCandidate candidate, string source, int actorUserId, CancellationToken token = default);

    Task DeleteAsync(GrammarFormAddition before, int actorUserId, CancellationToken token = default);

    /// <summary>Additions whose code, suffix and form key are now attested in their group (e.g. after LXX tagging); they stay until a maintainer removes them.</summary>
    Task<IReadOnlyList<AttestedAddition>> GetAttestedAsync(CancellationToken token = default);
}

/// <summary>An addition that has become attested, with the occurrences of the attested rows.</summary>
public sealed record AttestedAddition(int Id, string LemmaKey, string Code, string Suffix, string Form, int Occurrences)
{
    public override string ToString() => $"{LemmaKey} {Code}{(Suffix.Length > 0 ? "+" + Suffix : string.Empty)} {Form} ({Occurrences})";
}
