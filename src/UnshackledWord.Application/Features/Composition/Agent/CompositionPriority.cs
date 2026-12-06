namespace UnshackledWord.Application.Features.Composition.Agent;

/// <summary>
/// The priority of an entry for the AI selection (<see cref="CompositionSelectable.Priority"/>, lower first; docs/roadmaps/0034-word-composition/07-vocab.md,
/// "Priority"). Computed at run start, never stored: (1) entries of a vocab course by the <c>FrequencyRank</c> of their vocab entry, (2) then entries with
/// occurrences by occurrence count (highest first), (3) then the rest (null, ordered by key).
/// </summary>
public static class CompositionPriority
{
    /// <summary>Tier 2 starts here, far above any frequency rank (the largest course has about 8,000 entries).</summary>
    public const long OccurrenceBase = 1_000_000_000;

    /// <summary>More occurrences than this count as this many (the most used Strong's number has about 30,000).</summary>
    public const int OccurrenceCeiling = 100_000_000;

    public static long? Of(int? frequencyRank, int? occurrences)
    {
        if (frequencyRank is > 0)
        {
            return frequencyRank.Value;
        }

        return occurrences is > 0 ? OccurrenceBase + (OccurrenceCeiling - Math.Min(occurrences.Value, OccurrenceCeiling)) : null;
    }
}

/// <summary>A member of a vocab root family as the prompt context sees it.</summary>
public sealed record CompositionFamilyMember(string Key, string Word, string? Gloss, long? Priority, string? Composition);

/// <summary>Pure build of the <c>siblings</c> column of the package (07-vocab.md, section 3): up to 8 other keys of the same vocab root, most frequent first, with their confirmed composition.</summary>
public static class CompositionSiblings
{
    public static IReadOnlyList<CompositionSibling> Build(string entryKey, IEnumerable<CompositionFamilyMember> family) =>
        family
            .Where(m => m.Key != entryKey)
            .DistinctBy(m => m.Key, StringComparer.Ordinal)
            .OrderBy(m => m.Priority ?? long.MaxValue)
            .ThenBy(m => m.Key, StringComparer.Ordinal)
            .Take(CompositionPackage.MaxSiblings)
            .Select(m => new CompositionSibling(m.Key, m.Word, m.Gloss, m.Composition))
            .ToList();

    /// <summary>The composition of a sibling as text, <c>σύν + μαρτυρέω</c>: the words of the parts in order (a form without an entry as written); null without parts.</summary>
    public static string? Render(IEnumerable<(string? ComponentKey, string? ComponentForm)> parts, Func<string, string?> wordOf)
    {
        var words = parts.Select(p => p.ComponentKey is { } key ? wordOf(key) ?? key : p.ComponentForm).Where(w => !string.IsNullOrEmpty(w)).ToList();

        return words.Count == 0 ? null : string.Join(" + ", words);
    }
}
