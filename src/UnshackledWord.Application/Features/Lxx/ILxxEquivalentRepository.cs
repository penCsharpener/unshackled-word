namespace UnshackledWord.Application.Features.Lxx;

/// <summary>Reads for matching the MACULA Greek cells with the Swete text (roadmap 0043.2).</summary>
public interface ILxxEquivalentRepository
{
    /// <summary>The LXX verse key of every imported Hebrew MACULA token with an aligned STEP word, by token id.</summary>
    Task<IReadOnlyDictionary<string, int>> GetTokenVerseKeysAsync(CancellationToken token = default);

    /// <summary>All Swete words whose verse has a key, in reading order.</summary>
    Task<IReadOnlyList<LxxEquivalentVerseWord>> GetWordsAsync(CancellationToken token = default);

    /// <summary>The Strong's number of every tagged LXX word (proposed and confirmed), by word id.</summary>
    Task<IReadOnlyDictionary<int, string>> GetTagStrongsAsync(CancellationToken token = default);

    Task<IReadOnlyList<TbesgNumber>> GetTbesgNumbersAsync(CancellationToken token = default);
}

/// <param name="SweteRef">Swete's own reference of the verse.</param>
public sealed record LxxEquivalentVerseWord(int LxxWordId, int LxxRefId, string TextForm, string SweteRef, string Greek);

/// <param name="Note">TBESG's relation to another entry, e.g. <c>a Form of</c>.</param>
public sealed record TbesgNumber(int Number, string Lemma, string? Note);
