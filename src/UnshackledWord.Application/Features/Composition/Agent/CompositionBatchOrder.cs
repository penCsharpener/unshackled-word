using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Features.Composition.Agent;

/// <summary>A check row of an entry as the selection sees it (status <c>proposed</c>/<c>confirmed</c>, source).</summary>
public sealed record CompositionCheckRef(string Status, string Source);

/// <summary>
/// An entry the AI selection may pick. <see cref="Priority"/> is the rank of the order seam (lower first, null last): 0034.10 fills it from the vocab
/// frequency; until then the order is the key.
/// </summary>
public sealed record CompositionSelectable(string Key, int LanguageId, bool IsProperName, IReadOnlyList<CompositionCheckRef> Checks, long? Priority = null);

/// <summary>An entry with its rank in the run order (<see cref="CompositionBatchOrder.Rank"/>).</summary>
public sealed record CompositionRanked(int Rank, CompositionSelectable Entry);

/// <summary>Pure selection and ordering of the entries of a <c>composition</c> run (docs/roadmaps/0034-word-composition/06-ai-mode.md, "Selection").</summary>
public static class CompositionBatchOrder
{
    /// <summary>The order of the seam: priority ascending (null last), then the key.</summary>
    public static readonly IComparer<CompositionSelectable> ByPriorityThenKey = Comparer<CompositionSelectable>.Create(static (a, b) =>
    {
        var byPriority = (a.Priority ?? long.MaxValue).CompareTo(b.Priority ?? long.MaxValue);

        return byPriority != 0 ? byPriority : string.CompareOrdinal(a.Key, b.Key);
    });

    /// <summary>
    /// True when the AI may be asked about the entry: right language, not a proper name, no check row of either status. With
    /// <paramref name="includeChecked"/> an entry with check rows qualifies too, unless one of them is <c>human</c> (a human set is never sent) or a proposal
    /// of another source than the AI (a <c>vocab</c> proposal outranks a proposed AI set, and the entry has only one proposal slot).
    /// </summary>
    public static bool IsSelectable(CompositionSelectable entry, int languageId, bool includeChecked) =>
        entry.LanguageId == languageId
        && !entry.IsProperName
        && (entry.Checks.Count == 0
            || (includeChecked && entry.Checks.All(c => c.Source != StrongsComposition.SourceHuman
                && (c.Status != StrongsComposition.Proposed || c.Source == StrongsComposition.SourceAi))));

    /// <summary>The selectable entries in run order.</summary>
    public static List<CompositionSelectable> Order(IEnumerable<CompositionSelectable> entries, int languageId, bool includeChecked = false, IComparer<CompositionSelectable>? order = null) =>
        entries.Where(e => IsSelectable(e, languageId, includeChecked)).OrderBy(e => e, order ?? ByPriorityThenKey).ToList();

    /// <summary>
    /// The 1-based rank of every entry of the language that is not a proper name, in run order and independent of the check state, so a rank range keeps
    /// its meaning while entries get checked (and for a resumed run). The order seam (<paramref name="order"/>) is the one of <see cref="Order"/>.
    /// </summary>
    public static List<CompositionRanked> Rank(IEnumerable<CompositionSelectable> entries, int languageId, IComparer<CompositionSelectable>? order = null)
    {
        var ranked = new List<CompositionRanked>();

        foreach (var entry in entries.Where(e => e.LanguageId == languageId && !e.IsProperName).OrderBy(e => e, order ?? ByPriorityThenKey))
        {
            ranked.Add(new CompositionRanked(ranked.Count + 1, entry));
        }

        return ranked;
    }

    /// <summary>
    /// The entries of a run: the selectable ones (<see cref="IsSelectable"/>) whose rank is in <paramref name="fromRank"/>..<paramref name="toRank"/>
    /// (open end when null), in rank order, cut to <paramref name="limit"/>.
    /// </summary>
    public static List<CompositionRanked> Select(IEnumerable<CompositionSelectable> entries, int languageId, int fromRank, int? toRank, int limit, bool includeChecked, IComparer<CompositionSelectable>? order = null) =>
        Rank(entries, languageId, order)
            .Where(r => r.Rank >= fromRank && (toRank is null || r.Rank <= toRank) && IsSelectable(r.Entry, languageId, includeChecked))
            .Take(Math.Max(limit, 0))
            .ToList();

    /// <summary>The next batch: the first <paramref name="batchSize"/> selectable entries that are not in <paramref name="alreadySent"/> (keys of earlier batches of this run).</summary>
    public static List<CompositionSelectable> NextBatch(
        IEnumerable<CompositionSelectable> entries,
        int languageId,
        int batchSize,
        bool includeChecked = false,
        IReadOnlySet<string>? alreadySent = null,
        IComparer<CompositionSelectable>? order = null) =>
        Order(entries, languageId, includeChecked, order).Where(e => alreadySent is null || !alreadySent.Contains(e.Key)).Take(Math.Max(batchSize, 0)).ToList();
}
