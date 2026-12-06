using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Seeding.Derived;

/// <summary>A confirmed link row as stored (any source); the merge only needs what decides "protected" and "changed".</summary>
public sealed record ExistingCompositionLink(string ParentKey, string? ComponentKey, string? ComponentForm, string Kind, short Position, bool Hedged, string Source);

/// <summary>A confirmed check row as stored (any source).</summary>
public sealed record ExistingCompositionCheck(string Key, string Outcome, string Source);

/// <summary>An existing <c>StrongsGreekHebrewLinks</c> row (lexicon ids).</summary>
public sealed record ExistingLanguagePair(int GreekId, int HebrewId, string Source);

/// <summary>One Greek/Hebrew pair as lexicon ids, ready for <c>StrongsGreekHebrewLinks</c>.</summary>
public sealed record LanguagePairRow(int GreekId, int HebrewId);

/// <summary>The planned effect of one run: which keys are written, which text-parse sets go, and the counts a dry run reports.</summary>
public sealed class StrongsCompositionDiff
{
    /// <summary>Keys without a confirmed text-parse set that get one.</summary>
    public List<string> Added { get; } = [];

    /// <summary>Keys whose text-parse set disappears (the builder no longer produces one).</summary>
    public List<string> Removed { get; } = [];

    /// <summary>Keys whose text-parse set differs from the stored one.</summary>
    public List<string> Changed { get; } = [];

    public int Unchanged { get; set; }

    /// <summary>Keys the builder produced a set for but that hold a confirmed set of a higher source (human, ai, vocab); left alone.</summary>
    public List<string> ProtectedKeys { get; } = [];

    /// <summary>Keys to delete the confirmed text-parse rows of (removed + changed).</summary>
    public List<string> KeysToDelete => [.. Removed, .. Changed];

    /// <summary>Checks and links to insert (added + changed keys).</summary>
    public List<CompositionCheckResult> ChecksToInsert { get; } = [];

    public List<CompositionLinkResult> LinksToInsert { get; } = [];

    public List<LanguagePairRow> PairsToInsert { get; } = [];

    /// <summary>Existing <c>strongs-dict</c> pairs that are no longer produced.</summary>
    public List<LanguagePairRow> PairsToDelete { get; } = [];

    public int PairsAlreadyPresent { get; set; }

    /// <summary>Pairs whose Strong's key has no lexicon row.</summary>
    public int PairsUnmapped { get; set; }

    public int Changes => Added.Count + Removed.Count + Changed.Count + PairsToInsert.Count + PairsToDelete.Count;
}

/// <summary>
/// Pure merge of a builder result with the stored composition rows (roadmap 0034.7). Rules: only confirmed <c>text-parse</c> rows are replaced; a key that has
/// a confirmed set of another source (human &gt; ai &gt; vocab &gt; text-parse) is never touched; proposed rows are not read at all (they live beside the confirmed set).
/// A key is written only when its set differs, so a second run changes nothing.
/// </summary>
public static class StrongsCompositionMerge
{
    public const string PairSource = "strongs-dict";

    public static StrongsCompositionDiff Plan(StrongsCompositionResult result, IReadOnlyList<ExistingCompositionCheck> checks, IReadOnlyList<ExistingCompositionLink> links)
    {
        var diff = new StrongsCompositionDiff();

        var newChecks = result.Checks.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var newLinks = result.Links.GroupBy(l => l.ParentKey, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.OrderBy(l => l.Position).ToList(), StringComparer.Ordinal);

        var oldChecks = checks.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var oldLinks = links.GroupBy(l => l.ParentKey, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.OrderBy(l => l.Position).ToList(), StringComparer.Ordinal);

        var higher = new HashSet<string>(StringComparer.Ordinal);
        foreach (var check in checks.Where(c => c.Source != StrongsComposition.SourceTextParse))
        {
            higher.Add(check.Key);
        }

        foreach (var link in links.Where(l => l.Source != StrongsComposition.SourceTextParse))
        {
            higher.Add(link.ParentKey);
        }

        var allKeys = new SortedSet<string>(newChecks.Keys.Concat(newLinks.Keys).Concat(oldChecks.Keys).Concat(oldLinks.Keys), StringComparer.Ordinal);
        foreach (var key in allKeys)
        {
            var hasNew = newChecks.ContainsKey(key) || newLinks.ContainsKey(key);
            if (higher.Contains(key))
            {
                if (hasNew)
                {
                    diff.ProtectedKeys.Add(key);
                }

                continue;
            }

            var hasOld = oldChecks.ContainsKey(key) || oldLinks.ContainsKey(key);
            if (!hasNew && !hasOld)
            {
                continue;
            }

            if (hasNew && !hasOld)
            {
                diff.Added.Add(key);
            }
            else if (!hasNew)
            {
                diff.Removed.Add(key);
                continue;
            }
            else if (Signature(newChecks.GetValueOrDefault(key)?.Outcome, newLinks.GetValueOrDefault(key)?.Select(l => (l.ComponentKey, l.ComponentForm, l.Kind, l.Position, l.Hedged)))
                     == Signature(oldChecks.GetValueOrDefault(key)?.Outcome, oldLinks.GetValueOrDefault(key)?.Select(l => (l.ComponentKey, l.ComponentForm, l.Kind, l.Position, l.Hedged))))
            {
                diff.Unchanged++;
                continue;
            }
            else
            {
                diff.Changed.Add(key);
            }

            if (newChecks.TryGetValue(key, out var check))
            {
                diff.ChecksToInsert.Add(check);
            }

            if (newLinks.TryGetValue(key, out var keyLinks))
            {
                diff.LinksToInsert.AddRange(keyLinks);
            }
        }

        return diff;
    }

    /// <summary>
    /// Pairs of the dictionary as lexicon id pairs. Existing rows of another source (the text pairs of <c>strongs-links</c>) stay as they are and are not written
    /// again; existing <c>strongs-dict</c> rows that are no longer produced go.
    /// </summary>
    public static void PlanPairs(StrongsCompositionDiff diff, IReadOnlyList<CompositionLanguagePair> pairs, IReadOnlyDictionary<string, int> idByKey, IReadOnlyList<ExistingLanguagePair> existing)
    {
        var wanted = new HashSet<(int, int)>();
        foreach (var pair in pairs)
        {
            if (idByKey.TryGetValue(pair.GreekKey, out var greek) && idByKey.TryGetValue(pair.HebrewKey, out var hebrew))
            {
                wanted.Add((greek, hebrew));
            }
            else
            {
                diff.PairsUnmapped++;
            }
        }

        var present = existing.ToDictionary(p => (p.GreekId, p.HebrewId), p => p.Source);
        foreach (var pair in wanted.OrderBy(p => p.Item1).ThenBy(p => p.Item2))
        {
            if (present.ContainsKey(pair))
            {
                diff.PairsAlreadyPresent++;
            }
            else
            {
                diff.PairsToInsert.Add(new LanguagePairRow(pair.Item1, pair.Item2));
            }
        }

        foreach (var row in existing.Where(p => p.Source == PairSource && !wanted.Contains((p.GreekId, p.HebrewId))).OrderBy(p => p.GreekId).ThenBy(p => p.HebrewId))
        {
            diff.PairsToDelete.Add(new LanguagePairRow(row.GreekId, row.HebrewId));
        }
    }

    private static string Signature(string? outcome, IEnumerable<(string? Key, string? Form, string Kind, short Position, bool Hedged)>? links)
        => outcome + "|" + string.Join(";", (links ?? []).OrderBy(l => l.Position).Select(l => $"{l.Position}:{l.Kind}:{l.Key}:{l.Form}:{l.Hedged}"));
}
