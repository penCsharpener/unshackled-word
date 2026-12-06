using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.Composition.Review;

/// <summary>
/// The cycle rule of the confirmed sets (03-data-model.md, "no cycles A to B to A"): a component chain must never lead back to the parent.
/// Pure; <paramref name="graph"/> is parent to confirmed component keys (only what is reachable from the new components is needed).
/// </summary>
public static class CompositionCycleCheck
{
    /// <summary>The chain <c>parent, component, ..., parent</c> of the first new component that leads back to the parent, or null when there is none.</summary>
    public static IReadOnlyList<string>? FindCycle(string parent, IEnumerable<string> components, IReadOnlyDictionary<string, IReadOnlyList<string>> graph)
    {
        foreach (var component in components.Distinct(StringComparer.Ordinal))
        {
            if (Path(component, parent, graph) is { } path)
            {
                return [parent, .. path];
            }
        }

        return null;
    }

    /// <summary>The message the maintainer reads, e.g. <c>G0094 → G1342 → G0094</c>.</summary>
    public static string Message(IReadOnlyList<string> cycle) =>
        $"Cycle: {string.Join(" → ", cycle)}. A component chain must never lead back to the word itself.";

    private static List<string>? Path(string start, string target, IReadOnlyDictionary<string, IReadOnlyList<string>> graph)
    {
        var previous = new Dictionary<string, string?>(StringComparer.Ordinal) { [start] = null };
        var queue = new Queue<string>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            if (current == target)
            {
                var path = new List<string>();
                for (var node = current; node is not null; node = previous[node])
                {
                    path.Add(node);
                }

                path.Reverse();

                return path;
            }

            if (!graph.TryGetValue(current, out var next))
            {
                continue;
            }

            foreach (var key in next)
            {
                if (previous.TryAdd(key, current))
                {
                    queue.Enqueue(key);
                }
            }
        }

        return null;
    }
}

/// <summary>Builds the entry response from the stored rows and the lexicon (pure).</summary>
public static class CompositionReviewMapper
{
    public const string HighConfidence = "high";

    public static string LanguageName(int languageId) => languageId switch
    {
        CompositionLanguage.Greek => "greek",
        CompositionLanguage.Aramaic => "aramaic",
        _ => "hebrew",
    };

    /// <summary>The lexicon language id of a request language (<c>greek</c>, <c>hebrew</c>, <c>aramaic</c>); null for anything else.</summary>
    public static int? LanguageId(string? language) => language?.Trim().ToLowerInvariant() switch
    {
        "greek" => CompositionLanguage.Greek,
        "hebrew" => CompositionLanguage.Hebrew,
        "aramaic" => CompositionLanguage.Aramaic,
        _ => null,
    };

    public static CompositionEntryResponse ToResponse(StrongsCompositionEntry entry, IReadOnlyDictionary<string, CompositionLexiconRow> lexicon)
    {
        lexicon.TryGetValue(entry.Key, out var self);

        return new CompositionEntryResponse
        {
            Key = entry.Key,
            Lemma = self?.Word,
            Transliteration = self?.Transliteration,
            Gloss = self?.Gloss,
            Language = self is null ? null : LanguageName(self.LanguageId),
            State = entry.State,
            Confirmed = ToSet(entry, StrongsComposition.Confirmed, lexicon),
            Proposed = ToSet(entry, StrongsComposition.Proposed, lexicon),
        };
    }

    /// <summary>Every key an entry's parts name (to load their lexicon rows).</summary>
    public static IEnumerable<string> ComponentKeys(StrongsCompositionEntry entry) =>
        entry.Links.Where(l => l.ComponentKey is not null).Select(l => l.ComponentKey!);

    private static CompositionSetDto? ToSet(StrongsCompositionEntry entry, string status, IReadOnlyDictionary<string, CompositionLexiconRow> lexicon)
    {
        var check = entry.CheckOf(status);

        if (check is null)
        {
            return null;
        }

        return new CompositionSetDto
        {
            Status = status,
            Outcome = check.Outcome,
            Source = check.Source,
            Note = check.Note,
            Confidence = status == StrongsComposition.Proposed ? HighConfidence : null,
            AgentRunId = check.AgentRunId,
            UserId = check.UserId,
            UpdatedAt = check.UpdatedAt,
            Parts = entry.LinksOf(status).Select(l =>
            {
                CompositionLexiconRow? component = null;
                if (l.ComponentKey is not null)
                {
                    lexicon.TryGetValue(l.ComponentKey, out component);
                }

                return new CompositionPartDto
                {
                    Position = l.Position,
                    Kind = l.Kind,
                    Key = l.ComponentKey,
                    Form = l.ComponentForm,
                    Hedged = l.Hedged,
                    Lemma = component?.Word,
                    Transliteration = component?.Transliteration,
                    Gloss = component?.Gloss,
                };
            }).ToList(),
        };
    }
}
