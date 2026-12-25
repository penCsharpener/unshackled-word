namespace UnshackledWord.Application.Features.Speakers;

/// <summary>The speaker of one original word. <see cref="SpeakerId"/> null = quoted, but the speaker is open; the narrator has no value at all.</summary>
public sealed record SpeakerValue(int? SpeakerId, IReadOnlyList<int> AlternativeIds, string Origin);

/// <summary>A German word: its verse (BBCCCVVV) and position.</summary>
public readonly record struct SpeakerWordKey(int HebRefId, int Position);

/// <summary>
/// One German word with the values of the original words it is mapped to, in the order of the original (null = narrator; empty = not mapped),
/// and for an added word the German word it belongs to.
/// </summary>
public sealed record SpeakerGermanWord(int Position, IReadOnlyList<SpeakerValue?> Originals, SpeakerWordKey? Parent = null);

public sealed record SpeakerGermanVerse(int HebRefId, IReadOnlyList<SpeakerGermanWord> Words);

/// <summary>The speaker of every German word (roadmap 0041.4, 04-reader.md "German words"), pure.</summary>
public static class SpeakerTextResolver
{
    /// <summary>What a mapped word says; <c>Value</c> null = narrator.</summary>
    private readonly record struct Mapped(SpeakerValue? Value);

    /// <summary>
    /// <paramref name="verses"/> are consecutive verses of one book in text order, including the neighbour of the first and of the last wanted verse.
    /// Returns only the words that have a speaker.
    /// </summary>
    public static Dictionary<SpeakerWordKey, SpeakerValue> Resolve(IReadOnlyList<SpeakerGermanVerse> verses)
    {
        var words = new Dictionary<SpeakerWordKey, SpeakerGermanWord>();
        foreach (var verse in verses)
        {
            foreach (var word in verse.Words)
            {
                words[new SpeakerWordKey(verse.HebRefId, word.Position)] = word;
            }
        }

        var states = verses.Select(v => v.Words.Select(w => StateOf(new SpeakerWordKey(v.HebRefId, w.Position), words)).ToArray()).ToList();

        var result = new Dictionary<SpeakerWordKey, SpeakerValue>();
        for (var v = 0; v < verses.Count; v++)
        {
            for (var i = 0; i < states[v].Length; i++)
            {
                var value = states[v][i] is { } own ? own.Value : Between(states, v, i);
                if (value?.SpeakerId is not null)
                {
                    result[new SpeakerWordKey(verses[v].HebRefId, verses[v].Words[i].Position)] = value;
                }
            }
        }

        return result;
    }

    /// <summary>Rules 1 and 2: the majority of the mapped original words (then the first), for an added word the state of its parent.</summary>
    private static Mapped? StateOf(SpeakerWordKey key, IReadOnlyDictionary<SpeakerWordKey, SpeakerGermanWord> words)
    {
        var visited = new HashSet<SpeakerWordKey>();
        while (visited.Add(key) && words.TryGetValue(key, out var word))
        {
            if (word.Originals.Count > 0)
            {
                // GroupBy keeps the order of first appearance and OrderByDescending is stable, so a tie goes to the first
                var winner = word.Originals
                    .GroupBy(o => (Narrator: o is null, o?.SpeakerId))
                    .OrderByDescending(g => g.Count())
                    .First();
                return new Mapped(winner.First());
            }

            if (word.Parent is not { } parent)
            {
                break;
            }

            key = parent;
        }

        return null;
    }

    /// <summary>
    /// Rule 3: the speaker of the nearest mapped words before and after, when both agree. At the edge of a verse the missing one comes from the
    /// adjacent verse (at the edge of the book there is none, and the one neighbour decides). A verse without any mapped word stays without speaker.
    /// </summary>
    private static SpeakerValue? Between(List<Mapped?[]> states, int verse, int index)
    {
        var own = states[verse];
        var before = own.Take(index).LastOrDefault(s => s is not null);
        var after = own.Skip(index + 1).FirstOrDefault(s => s is not null);
        if (before is null && after is null)
        {
            return null;
        }

        before ??= verse > 0 ? states[verse - 1].LastOrDefault(s => s is not null) ?? new Mapped(null) : after;
        after ??= verse < states.Count - 1 ? states[verse + 1].FirstOrDefault(s => s is not null) ?? new Mapped(null) : before;

        return before?.Value is { SpeakerId: { } speaker } value && after?.Value?.SpeakerId == speaker ? value : null;
    }
}
