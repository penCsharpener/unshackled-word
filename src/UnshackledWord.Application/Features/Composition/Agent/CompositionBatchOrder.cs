using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Features.Composition.Agent;

/// <summary>A check row of an entry as the selection sees it (status <c>proposed</c>/<c>confirmed</c>, source).</summary>
public sealed record CompositionCheckRef(string Status, string Source);

/// <summary>
/// An entry the AI selection may pick. <see cref="Priority"/> is the rank of the order seam (lower first, null last): 0034.10 fills it from the vocab
/// frequency; until then the order is the key.
/// </summary>
public sealed record CompositionSelectable(string Key, int LanguageId, bool IsProperName, IReadOnlyList<CompositionCheckRef> Checks, long? Priority = null);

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
    /// <paramref name="includeChecked"/> an entry with check rows qualifies too, unless one of them is <c>human</c> (a human set is never sent).
    /// </summary>
    public static bool IsSelectable(CompositionSelectable entry, int languageId, bool includeChecked) =>
        entry.LanguageId == languageId
        && !entry.IsProperName
        && (entry.Checks.Count == 0 || (includeChecked && entry.Checks.All(c => c.Source != StrongsComposition.SourceHuman)));

    /// <summary>The selectable entries in run order.</summary>
    public static List<CompositionSelectable> Order(IEnumerable<CompositionSelectable> entries, int languageId, bool includeChecked = false, IComparer<CompositionSelectable>? order = null) =>
        entries.Where(e => IsSelectable(e, languageId, includeChecked)).OrderBy(e => e, order ?? ByPriorityThenKey).ToList();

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
