namespace UnshackledWord.Seeding.Speakers;

/// <summary>The first and last line of a span in the word list (both inclusive).</summary>
public sealed record SpeakerSpanRange(SpeakerSpan Span, int Start, int End);

/// <summary>
/// Finds the words of every span in the word list (roadmap 0041.3). Pure. A boundary is a clear id. Where the source has none ("n", "nNOCLEARID") but the other
/// boundary is known, the span reaches from there to the border of the quotation (depth 2 or more; words with depth 0 are passed), not beyond the verses of the speech.
/// </summary>
public static class SpeakerSpanResolver
{
    public static (List<SpeakerSpanRange> Ranges, List<string> Errors) Resolve(IReadOnlyList<SpeakerListWord> words, IReadOnlyList<SpeakerSpan> spans)
    {
        var byClearId = new Dictionary<string, int>(words.Count, StringComparer.Ordinal);
        var byId = new Dictionary<string, int>(words.Count, StringComparer.Ordinal);
        for (var i = 0; i < words.Count; i++)
        {
            if (IsUsable(words[i].ClearId))
            {
                byClearId.TryAdd(words[i].ClearId, i);
            }

            byId.TryAdd(words[i].Id, i);
        }

        int? Find(string boundary)
        {
            if (!IsUsable(boundary))
            {
                return null;
            }

            // a word whose own clear id is missing is only reachable by the id column: the boundary without the leading "n", plus morpheme number 1
            return byClearId.TryGetValue(boundary, out var index) || byId.TryGetValue(boundary[1..] + "1", out index) ? index : null;
        }

        var ranges = new List<SpeakerSpanRange>(spans.Count);
        var errors = new List<string>();
        foreach (var span in spans)
        {
            var start = Find(span.StartId);
            var end = Find(span.EndId);
            if (start is null && end is { } last)
            {
                var i = last;
                while (i > 0 && words[i - 1].Verse.CompareTo(span.FirstVerse) >= 0 && words[i - 1].Depth != 1)
                {
                    i--;
                }

                start = FirstQuoted(words, i, last, 1);
            }
            else if (end is null && start is { } first)
            {
                var i = first;
                while (i < words.Count - 1 && words[i + 1].Verse.CompareTo(span.LastVerse) <= 0 && words[i + 1].Depth != 1)
                {
                    i++;
                }

                end = FirstQuoted(words, i, first, -1);
            }

            if (start is { } from && end is { } to && from <= to)
            {
                ranges.Add(new SpeakerSpanRange(span, from, to));
            }
            else
            {
                errors.Add($"Span without usable boundaries: {span.Key} ({span.StartId} to {span.EndId}).");
            }
        }

        return (ranges, errors);
    }

    private static bool IsUsable(string clearId) => clearId.Length > 1 && clearId != "nNOCLEARID";

    /// <summary>Steps over depth 0 words at the far border of a quotation.</summary>
    private static int FirstQuoted(IReadOnlyList<SpeakerListWord> words, int from, int to, int step)
    {
        while (from != to && words[from].Depth < 2)
        {
            from += step;
        }

        return from;
    }
}
