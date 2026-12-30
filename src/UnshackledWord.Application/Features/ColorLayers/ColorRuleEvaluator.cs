using UnshackledWord.Application.Features.Seed.Anchoring;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>A source word a rule hits. <see cref="Excluded"/>: left out by an exception.</summary>
public sealed record ColorRuleOccurrence(ColorSourceWordRow Word, ColorRuleHit Hit, string Strongs, bool Excluded);

/// <summary>Resolves rules over the whole Bible: the hit counts of the layer and the preview.</summary>
public static class ColorRuleEvaluator
{
    /// <summary>The words to load for the rules in one testament; null when no rule can hit there.</summary>
    public static ColorSourceFilter? Filter(bool hebrew, IReadOnlyCollection<ColorRuleDefinition> rules)
    {
        var classes = rules.SelectMany(r => r.WordClasses).ToHashSet();
        var listed = rules.SelectMany(r => r.Keys)
            .Concat(classes.Contains("cardinal") ? ColorRuleMatcher.CardinalKeys : [])
            .Concat(classes.Contains("ordinal") ? ColorRuleMatcher.OrdinalKeys : [])
            .Where(k => ColorRuleMatcher.IsHebrewKey(k) == hebrew)
            // without the letter: the matcher decides about letters
            .Select(k => char.IsLetter(k[^1]) ? k[..^1] : k)
            .Distinct()
            .ToList();

        var grammar = new List<string>();
        if (classes.Contains("person"))
        {
            grammar.Add(hebrew ? "Np[mf]" : "^[NA]-[A-Z0-9]+-P$");
        }

        if (classes.Contains("place"))
        {
            grammar.Add(hebrew ? "Npl" : "^[NA]-[A-Z0-9]+-L$");
        }

        if (classes.Contains("people"))
        {
            grammar.Add(hebrew ? "Ng" : "^[NA]-[A-Z0-9]+-(PG|LG)$");
        }

        return listed.Count == 0 && grammar.Count == 0
            ? null
            : new ColorSourceFilter(listed.Count == 0 ? null : AnyOf(listed), grammar.Count == 0 ? null : string.Join('|', grammar));
    }

    /// <summary>
    /// A regular expression that finds the same as <c>a|b|c</c>, with the common beginnings written once: word groups bring up to a thousand keys, and
    /// Postgres needs about seven times as long for the plain list.
    /// </summary>
    public static string AnyOf(IReadOnlyCollection<string> keys)
    {
        // a key that ends here is found whatever follows
        if (keys.Contains(string.Empty))
        {
            return string.Empty;
        }

        var branches = keys.GroupBy(k => k[0]).OrderBy(g => g.Key).Select(g => g.Key + AnyOf(g.Select(k => k[1..]).ToList())).ToList();
        if (branches.Count == 1)
        {
            return branches[0];
        }

        return branches.All(b => b.Length == 1) ? $"[{string.Concat(branches)}]" : $"(?:{string.Join('|', branches)})";
    }

    public static IEnumerable<ColorRuleOccurrence> Occurrences(bool hebrew, ColorRuleDefinition rule, IReadOnlyCollection<ColorExceptionRow> exceptions,
        IEnumerable<ColorSourceWordRow> words)
    {
        var excluded = exceptions.ToDictionary(e => (e.LxxRefId, e.Position, e.Occurrence), e => e.WordHash);
        foreach (var word in words)
        {
            var roots = ColorRuleMatcher.Roots(word.Strongs);
            var hit = ColorRuleMatcher.Match(rule, new ColorGrammar(hebrew, roots, word.Grammar ?? string.Empty));
            if (hit == ColorRuleHit.None)
            {
                continue;
            }

            var strongs = roots.FirstOrDefault(r => rule.Keys.Any(k => ColorRuleMatcher.KeyMatches(k, r))) ?? roots[0];
            yield return new ColorRuleOccurrence(word, hit, strongs,
                excluded.TryGetValue((word.LxxRefId, word.Position, word.Occurrence), out var hash) && hash == SourceKey.Hash(word.Text));
        }
    }

    /// <summary>
    /// The German words of the unrevised Elb1871 a rule colours, per STEP word: content words of the linked ones. A link into another verse counts only
    /// for a word without a link into its own, as in the chapter.
    /// </summary>
    public static ILookup<int, (int HebRefId, int Position)> German(IReadOnlyList<ColorGermanLinkRow> links)
    {
        var usable = links.GroupBy(l => (l.HebRefId, l.Position))
            .SelectMany(g => g.Any(l => l.OwnVerse) ? g.Where(l => l.OwnVerse) : g);

        return usable.GroupBy(l => l.StepWordId)
            .SelectMany(g => ColorRuleMatcher.ContentWords(g.DistinctBy(l => (l.HebRefId, l.Position)).ToList(), l => l.Stts)
                .Select(l => (Step: g.Key, Word: (l.HebRefId, l.Position))))
            .ToLookup(x => x.Step, x => x.Word);
    }
}
