using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Features.Lxx;

/// <summary>Read access to the LXX equivalents of Hebrew words (roadmap 0043.4); <see cref="LxxEquivalentResolver"/> applies the precedence.</summary>
public interface ILxxEquivalentReadRepository
{
    /// <summary>
    /// The MACULA morphemes with a certain equivalent and the confirmed <c>LxxHebrewLinks</c> of the given STEP Hebrew words. Both lists are empty while
    /// MACULA is not imported.
    /// </summary>
    Task<LxxEquivalentRows> GetByStepWordIdsAsync(IReadOnlyCollection<int> stepWordIds, CancellationToken token = default);

    /// <summary>The Hebrew words whose MACULA equivalent is certainly one of these LXX words (roadmap 0043.5), each pair once, ordered by both ids.</summary>
    Task<IReadOnlyList<LxxMaculaLinkRow>> GetMaculaLinksAsync(IReadOnlyCollection<int> lxxWordIds, CancellationToken token = default);

    /// <summary>Every occurrence of a Hebrew number (roadmap 0043.6), whether it has an equivalent or not.</summary>
    Task<LxxMainWordRows> GetMainWordsOfHebrewAsync(IReadOnlyCollection<string> keys, CancellationToken token = default);

    /// <summary>
    /// The Hebrew words one of whose Greek words may have one of these numbers (roadmap 0043.6); the number in effect follows from
    /// <see cref="LxxEquivalentResolver.ResolveMainWords"/>.
    /// </summary>
    Task<LxxMainWordRows> GetMainWordsOfGreekAsync(IReadOnlyCollection<string> keys, CancellationToken token = default);

    /// <summary>Morphemes MACULA gives a Greek number for: all of them, and those that are content words.</summary>
    Task<LxxContentShareRow> GetContentShareAsync(IReadOnlyCollection<string> greekKeys, CancellationToken token = default);

    /// <summary>All lexicon variants of the given numbers, ordered by number and variant.</summary>
    Task<IReadOnlyList<LexiconEntry>> GetLexiconAsync(IReadOnlyCollection<int> numbers, bool hebrew, CancellationToken token = default);
}

/// <param name="Tokens">One row per content morpheme; a word without one has a single row with <see cref="LxxMainWordTokenRow.IsContent"/> false.</param>
/// <param name="Confirmed">In Greek reading order.</param>
public sealed record LxxMainWordRows(IReadOnlyList<LxxMainWordTokenRow> Tokens, IReadOnlyList<LxxMainWordLinkRow> Confirmed);

public sealed class LxxMainWordTokenRow
{
    public int StepWordId { get; init; }
    public int LxxRefId { get; init; }

    /// <summary>The word's root number without the instance suffix.</summary>
    public string? HebrewStrongs { get; init; }

    public bool IsContent { get; init; }
    public bool HasForm { get; init; }
    public string? Strongs { get; init; }
    public int? LxxWordId { get; init; }

    /// <summary>Strong's number of the LXX word's confirmed tag.</summary>
    public string? ConfirmedStrongs { get; init; }

    /// <summary>The LXX word has a confirmed link, whichever Hebrew word it leads to.</summary>
    public bool LxxWordHasConfirmedLink { get; init; }
}

public sealed class LxxMainWordLinkRow
{
    public int StepWordId { get; init; }
    public int LxxWordId { get; init; }

    /// <summary>Daniel: <c>og</c> or <c>th</c>, otherwise empty.</summary>
    public string TextForm { get; init; } = "";

    /// <summary>Strong's number and morphology of the LXX word's confirmed tag.</summary>
    public string? ConfirmedStrongs { get; init; }

    public string? Morphology { get; init; }
}

public sealed class LxxContentShareRow
{
    public int Total { get; init; }
    public int Content { get; init; }
}

/// <summary>One LXX word and a Hebrew word MACULA gives it for.</summary>
public sealed class LxxMaculaLinkRow
{
    public int LxxWordId { get; init; }
    public int StepWordId { get; init; }

    /// <summary>The LXX word has a confirmed link, whichever Hebrew word it leads to.</summary>
    public bool LxxWordHasConfirmedLink { get; init; }

    /// <summary>The Hebrew word has a confirmed link, whichever LXX word it leads to.</summary>
    public bool HebrewWordHasConfirmedLink { get; init; }
}

/// <param name="Tokens">In Hebrew order per word.</param>
/// <param name="Confirmed">In Greek reading order.</param>
public sealed record LxxEquivalentRows(IReadOnlyList<LxxEquivalentTokenRow> Tokens, IReadOnlyList<LxxConfirmedLinkRow> Confirmed);

/// <summary>The LXX unit an equivalent stands in; all null when it is not certain which one.</summary>
public abstract class LxxEquivalentUnitRow
{
    public int StepWordId { get; init; }
    public int? BibleBookId { get; init; }
    public int? Chapter { get; init; }
    public int? Verse { get; init; }
    public int? Subverse { get; init; }

    /// <summary>The Elberfelder verse the reader shows the unit at.</summary>
    public int? ReaderHebRefId { get; init; }

    /// <summary>Strong's number of the LXX word's confirmed tag.</summary>
    public string? ConfirmedStrongs { get; init; }
}

public sealed class LxxEquivalentTokenRow : LxxEquivalentUnitRow
{
    public string Original { get; init; } = "";
    public string Form { get; init; } = "";
    public string? Strongs { get; init; }
    public int? LxxWordId { get; init; }

    /// <summary>The LXX word has a confirmed link, whichever Hebrew word it leads to.</summary>
    public bool LxxWordHasConfirmedLink { get; init; }
}

public sealed class LxxConfirmedLinkRow : LxxEquivalentUnitRow
{
    public int LxxWordId { get; init; }
    public string Greek { get; init; } = "";

    /// <summary>Daniel: <c>og</c> or <c>th</c>, otherwise empty.</summary>
    public string TextForm { get; init; } = "";
}
