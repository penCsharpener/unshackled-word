namespace UnshackledWord.Application.Features.Lxx;

/// <summary>Reads and writes for matching the MACULA Greek cells with the Swete text (roadmap 0043.2/0043.3, migration 0087).</summary>
public interface ILxxEquivalentRepository
{
    /// <summary>The aligned STEP word of every imported Hebrew MACULA token whose verse has an LXX verse key, by token id.</summary>
    Task<IReadOnlyDictionary<string, LxxEquivalentStepWord>> GetTokenStepWordsAsync(CancellationToken token = default);

    /// <summary>All Swete words whose verse has a key, in reading order.</summary>
    Task<IReadOnlyList<LxxEquivalentVerseWord>> GetWordsAsync(CancellationToken token = default);

    /// <summary>The same words for the verse keys of one book.</summary>
    Task<IReadOnlyList<LxxEquivalentVerseWord>> GetWordsAsync(int bibleBookId, CancellationToken token = default);

    /// <summary>True when there are MACULA tokens with a Greek cell, LXX verses with a key and Greek lexicon entries.</summary>
    Task<bool> HasInputAsync(CancellationToken token = default);

    /// <summary>The Hebrew MACULA tokens of one book that have a Greek cell or a derived value.</summary>
    Task<IReadOnlyList<LxxEquivalentToken>> GetTokensAsync(int bibleBookId, CancellationToken token = default);

    /// <summary>Writes the derived columns of the given tokens in one transaction; returns the rows written.</summary>
    Task<int> SaveAsync(IReadOnlyList<LxxEquivalentValue> values, CancellationToken token = default);

    /// <summary>The Strong's number of every tagged LXX word (proposed and confirmed), by word id.</summary>
    Task<IReadOnlyDictionary<int, string>> GetTagStrongsAsync(CancellationToken token = default);

    /// <summary>The Hebrew words of our confirmed <c>LxxHebrewLinks</c>, by LXX word id, in Hebrew order. Read only: MACULA never writes there.</summary>
    Task<IReadOnlyDictionary<int, IReadOnlyList<LxxConfirmedHebrewWord>>> GetConfirmedHebrewWordsAsync(CancellationToken token = default);

    Task<IReadOnlyList<TbesgNumber>> GetTbesgNumbersAsync(CancellationToken token = default);
}

/// <summary>One Hebrew MACULA token: the source cells and what the derived columns hold now.</summary>
/// <param name="LxxRefId">The LXX verse key of its aligned STEP word.</param>
public sealed record LxxEquivalentToken(string TokenId, string Class, int? LxxRefId, string? SourceForm, string? SourceStrongs, string? Form, string? Strongs, int? LxxWordId);

/// <summary>The derived columns <c>LxxForm</c>, <c>LxxStrongs</c> and <c>LxxWordId</c> of one token.</summary>
public sealed record LxxEquivalentValue(string TokenId, string? Form, string? Strongs, int? LxxWordId);

/// <param name="Hebrew">The word as STEP writes it.</param>
public sealed record LxxEquivalentStepWord(int StepWordId, int LxxRefId, string Hebrew);

public sealed record LxxConfirmedHebrewWord(int StepWordId, string Hebrew);

/// <param name="SweteRef">Swete's own reference of the verse.</param>
public sealed record LxxEquivalentVerseWord(int LxxWordId, int LxxRefId, string TextForm, string SweteRef, string Greek);

/// <param name="Note">TBESG's relation to another entry, e.g. <c>a Form of</c>.</param>
public sealed record TbesgNumber(int Number, string Lemma, string? Note);
