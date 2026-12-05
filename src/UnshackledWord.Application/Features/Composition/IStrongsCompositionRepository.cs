using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Features.Composition;

/// <summary>A confirmed part with the component's lexicon entry (null fields when the key is missing in the lexicon or only a form is known).</summary>
public sealed class StrongsCompositionPartRow
{
    public string ParentKey { get; init; } = default!;
    public short Position { get; init; }
    public string? ComponentKey { get; init; }
    public string? ComponentForm { get; init; }
    public string Kind { get; init; } = default!;
    public bool Hedged { get; init; }
    public string Source { get; init; } = default!;

    /// <summary><c>StepStrongsLexicon.OriginalWord</c> of the component.</summary>
    public string? Lemma { get; init; }

    public string? Transliteration { get; init; }
    public string? Gloss { get; init; }
}

/// <summary>The confirmed composition of the match keys of one entry (roadmap 0034, read by the Strong's summary).</summary>
public sealed class StrongsCompositionSet
{
    public static readonly StrongsCompositionSet Empty = new([], []);

    public StrongsCompositionSet(IReadOnlyList<StrongsCompositionPartRow> parts, IReadOnlyList<StrongsCompositionCheckDbo> checks)
    {
        Checks = checks;
        Parts = Merge(parts);
        State = StrongsComposition.State(checks.Select(x => x.Outcome));
    }

    /// <summary>Confirmed parts over all match keys, by position; a component that two variant keys share appears once (first by position, then key).</summary>
    public IReadOnlyList<StrongsCompositionPartRow> Parts { get; }

    /// <summary>The confirmed check rows of the match keys.</summary>
    public IReadOnlyList<StrongsCompositionCheckDbo> Checks { get; }

    /// <summary><c>unchecked</c>, <c>links</c>, <c>primitive</c>, <c>foreign</c> or <c>unknown</c> (<see cref="StrongsComposition.State"/>).</summary>
    public string State { get; }

    private static List<StrongsCompositionPartRow> Merge(IEnumerable<StrongsCompositionPartRow> parts)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return parts
            .OrderBy(x => x.Position)
            .ThenBy(x => x.ParentKey, StringComparer.Ordinal)
            .Where(x => seen.Add(x.ComponentKey ?? "form:" + x.ComponentForm))
            .ToList();
    }
}

/// <summary>Both sets (confirmed and proposed) and both check rows of one key, for the editor and the review.</summary>
public sealed record StrongsCompositionEntry(string Key, IReadOnlyList<StrongsCompositionLinkDbo> Links, IReadOnlyList<StrongsCompositionCheckDbo> Checks)
{
    public IEnumerable<StrongsCompositionLinkDbo> LinksOf(string status) => Links.Where(x => x.Status == status).OrderBy(x => x.Position);

    public StrongsCompositionCheckDbo? CheckOf(string status) => Checks.FirstOrDefault(x => x.Status == status);

    /// <summary>State from the confirmed check only; a proposal alone leaves the entry unchecked.</summary>
    public string State => StrongsComposition.State(Checks.Where(x => x.Status == StrongsComposition.Confirmed).Select(x => x.Outcome));
}

/// <summary>Reads of the word composition tables by Strong's key (roadmap 0034). Keys are <c>StepStrongsLexicon.StrongsKey</c> values.</summary>
public interface IStrongsCompositionRepository
{
    /// <summary>Confirmed parts (with the component's lexicon entry) and confirmed checks of the given match keys.</summary>
    Task<StrongsCompositionSet> GetConfirmedAsync(IReadOnlyCollection<string> keys, CancellationToken token = default);

    /// <summary>All link rows and check rows (both statuses) of one key.</summary>
    Task<StrongsCompositionEntry> GetEntryAsync(string key, CancellationToken token = default);
}
