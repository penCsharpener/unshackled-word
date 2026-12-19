namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>Public reads of the Grammatik page (roadmap 0037.2): lemma candidates for the search and one group with its rows.</summary>
public interface ILemmaFormsReadRepository
{
    /// <summary>All groups of the language (all languages when null), with the German gloss; the filtering and ranking is <see cref="LemmaSearch"/>.</summary>
    Task<IReadOnlyList<LemmaGroupInfo>> GetGroupsAsync(string? language, CancellationToken token = default);

    /// <summary>The group with this <c>LemmaKey</c> (exact, NFC), or null.</summary>
    Task<LemmaGroupInfo?> FindGroupAsync(string lemmaKey, CancellationToken token = default);

    /// <summary>The rows of a group, unordered between paradigm groups (callers group them).</summary>
    Task<IReadOnlyList<LemmaFormInfo>> GetFormsAsync(int groupId, CancellationToken token = default);

    /// <summary>The distinct NT spellings (<c>StepGreekWords.Greek</c>, with punctuation as in the source) of words of these Strong's variants with this morphology code.</summary>
    Task<IReadOnlyList<string>> GetGreekSurfacesAsync(IReadOnlyList<string> strongs, string code, CancellationToken token = default);
}
