namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>Public reads of the Grammatik page (roadmap 0037.2): lemma candidates for the search and one group with its rows.</summary>
public interface ILemmaFormsReadRepository
{
    /// <summary>All groups of the language (all languages when null), with the German gloss; the filtering and ranking is <see cref="LemmaSearch"/>.</summary>
    Task<IReadOnlyList<LemmaGroupInfo>> GetGroupsAsync(string? language, CancellationToken token = default);

    /// <summary>Elberfelder renderings per base Strong's number for the languages of the search; empty until the statistics were refreshed once.</summary>
    Task<IReadOnlyList<LemmaRenderingInfo>> GetRenderingsAsync(string? language, CancellationToken token = default);

    /// <summary>The group with this <c>LemmaKey</c> (exact, NFC), or null.</summary>
    Task<LemmaGroupInfo?> FindGroupAsync(string lemmaKey, CancellationToken token = default);

    /// <summary>The lemma keys of the groups with this Strong's number as base number or variant (exact), ordered; empty when none (roadmap 0037.8f).</summary>
    Task<IReadOnlyList<string>> FindLemmaKeysByStrongsAsync(string strongs, CancellationToken token = default);

    /// <summary>The rows of a group, unordered between paradigm groups (callers group them).</summary>
    Task<IReadOnlyList<LemmaFormInfo>> GetFormsAsync(int groupId, CancellationToken token = default);

    /// <summary>The German glosses of a lemma group (roadmap 0037.8): the confirmed ones, and the proposed ones too when <paramref name="includeProposed"/> (maintainers only); rejected glosses never.</summary>
    Task<IReadOnlyList<FormGlossInfo>> GetGlossesAsync(string lemmaKey, bool includeProposed, CancellationToken token = default);

    /// <summary>The distinct NT spellings (<c>StepGreekWords.Greek</c>, with punctuation as in the source) of words of these Strong's variants with this morphology code.</summary>
    Task<IReadOnlyList<string>> GetGreekSurfacesAsync(IReadOnlyList<string> strongs, string code, CancellationToken token = default);

    /// <summary>The distinct spellings (<c>LxxWords.Greek</c>) of LXX words tagged with one of these Strong's numbers and this morphology code; <paramref name="status"/> (<c>confirmed</c>/<c>proposed</c>) narrows the tags, null takes both.</summary>
    Task<IReadOnlyList<string>> GetLxxSurfacesAsync(IReadOnlyList<string> strongs, string code, string? status, CancellationToken token = default);

    /// <summary>The distinct (grammar, normalised text) pairs of the Hebrew/Aramaic words of these Strong's variants (as in <c>StepHebrewWords</c>, with prefixes); the caller reduces them to the root segment.</summary>
    Task<IReadOnlyList<HebrewWordSurface>> GetHebrewSurfacesAsync(IReadOnlyList<string> strongs, CancellationToken token = default);
}

/// <summary>Grammar code and segmented text of one Hebrew/Aramaic spelling, both with their <c>/</c> separators.</summary>
public sealed record HebrewWordSurface(string Grammar, string HebrewNormalised);

/// <summary>German gloss of one code (and Hebrew suffix, empty when none) of a lemma group; <paramref name="Status"/> is <c>confirmed</c> or <c>proposed</c>.</summary>
public sealed record FormGlossInfo(string Code, string Suffix, string Gloss, string Status);
