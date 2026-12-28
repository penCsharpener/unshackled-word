using UnshackledWord.Application.Features.Speakers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>
/// A German word of a chapter. <see cref="Links"/>: the STEP words it stands for (empty = none). <see cref="Parent"/>: the word an added word belongs to.
/// <see cref="BasePosition"/>: its position in the unrevised Elb1871, null for a word only a revision has.
/// <see cref="Added"/>: a word the translation added, which no rule colours.
/// </summary>
public sealed record ColorGermanWord(SpeakerWordKey Key, int? BasePosition, IReadOnlyList<int> Links, SpeakerWordKey? Parent = null,
    bool Added = false);

/// <summary>What a reader tag stores. A correction names a word of the unrevised Elb1871: true = added to the projection, false = left out.</summary>
public sealed record ColorTagEncoding(IReadOnlySet<int> Source, IReadOnlyDictionary<SpeakerWordKey, bool> Corrections);

/// <summary>
/// All projection of colour tags (roadmap 0044.4, docs/roadmaps/0044-color-coding/03-span-investigation.md "Recommended model"), pure. A tag is a set
/// of source words plus corrections for German words. German words come in text order and are those of one chapter, so the filling works over verse
/// borders.
/// </summary>
public static class ColorTagResolver
{
    /// <summary>
    /// The German words of a tag: words linked to a source word of the set, added words whose parent is coloured, words with neither link nor parent
    /// between two coloured words, and then the corrections, which always win.
    /// </summary>
    public static HashSet<SpeakerWordKey> German(IReadOnlyList<ColorGermanWord> words, IReadOnlySet<int> source,
        IReadOnlyDictionary<SpeakerWordKey, bool>? corrections = null)
    {
        var byKey = words.ToDictionary(w => w.Key);
        var coloured = words.Where(w => Anchor(w, byKey).Links.Any(source.Contains)).Select(w => w.Key).ToHashSet();

        var free = words.Select(w => w.Links.Count == 0 && w.Parent is null).ToArray();
        coloured.UnionWith(Between(words.Select(w => w.Key).ToList(), free, coloured));

        if (corrections is { Count: > 0 })
        {
            foreach (var word in words)
            {
                if (word.BasePosition is { } position && corrections.TryGetValue(new SpeakerWordKey(word.Key.HebRefId, position), out var added))
                {
                    if (added)
                    {
                        coloured.Add(word.Key);
                    }
                    else
                    {
                        coloured.Remove(word.Key);
                    }
                }
            }
        }

        return coloured;
    }

    /// <summary>
    /// The original words of a tag: the set, and words no German word is linked to (mostly Greek articles) between two words of it.
    /// </summary>
    /// <param name="words">The STEP word ids of the chapter in the order of the original.</param>
    /// <param name="linked">The STEP words that any German word is linked to.</param>
    public static HashSet<int> Original(IReadOnlyList<int> words, IReadOnlySet<int> linked, IReadOnlySet<int> source)
    {
        var coloured = words.Where(source.Contains).ToHashSet();
        var free = words.Select(id => !linked.Contains(id) && !source.Contains(id)).ToArray();
        coloured.UnionWith(Between(words, free, coloured));

        return coloured;
    }

    /// <summary>
    /// The reverse direction: what to store for a selection made in the shown text, so that it comes back exactly in the unrevised Elb1871. Null when no
    /// selected word has a source word.
    /// </summary>
    /// <param name="baseWords">The chapter in the unrevised Elb1871.</param>
    /// <param name="shownWords">The chapter as shown (the same list at level 0).</param>
    /// <param name="selected">The selected words of <paramref name="shownWords"/>.</param>
    /// <param name="chapter">The STEP word ids of the chapter; a tag holds no others.</param>
    public static ColorTagEncoding? Encode(IReadOnlyList<ColorGermanWord> baseWords, IReadOnlyList<ColorGermanWord> shownWords,
        IReadOnlySet<SpeakerWordKey> selected, IReadOnlySet<int> chapter)
    {
        var byKey = shownWords.ToDictionary(w => w.Key);
        var chosen = shownWords.Where(w => selected.Contains(w.Key)).ToList();
        var source = chosen.SelectMany(w => Anchor(w, byKey).Links).Where(chapter.Contains).ToHashSet();
        if (source.Count == 0)
        {
            return null;
        }

        static SpeakerWordKey? BaseKey(ColorGermanWord w) => w.BasePosition is { } position ? new SpeakerWordKey(w.Key.HebRefId, position) : null;

        var wanted = chosen.Select(BaseKey).OfType<SpeakerWordKey>().ToHashSet();
        // base words that the shown text does not have were never offered for selection: the links alone decide about them
        var offered = shownWords.Select(BaseKey).OfType<SpeakerWordKey>().ToHashSet();
        var projected = German(baseWords, source);
        var corrections = baseWords.Select(w => w.Key)
            .Where(key => offered.Contains(key) && wanted.Contains(key) != projected.Contains(key))
            .ToDictionary(key => key, wanted.Contains);

        return new ColorTagEncoding(source, corrections);
    }

    /// <summary>The word whose links count: the word itself, or for a word without links the first of its parents that has some.</summary>
    private static ColorGermanWord Anchor(ColorGermanWord word, IReadOnlyDictionary<SpeakerWordKey, ColorGermanWord> words)
    {
        var visited = new HashSet<SpeakerWordKey> { word.Key };
        while (word.Links.Count == 0 && word.Parent is { } parent && visited.Add(parent) && words.TryGetValue(parent, out var next))
        {
            word = next;
        }

        return word;
    }

    /// <summary>The free words whose nearest words that are not free, before and after, are both coloured.</summary>
    private static List<T> Between<T>(IReadOnlyList<T> words, bool[] free, IReadOnlySet<T> coloured)
    {
        var result = new List<T>();
        var open = new List<T>();
        var afterColoured = false;
        for (var i = 0; i < words.Count; i++)
        {
            if (free[i])
            {
                if (afterColoured)
                {
                    open.Add(words[i]);
                }

                continue;
            }

            afterColoured = coloured.Contains(words[i]);
            if (afterColoured)
            {
                result.AddRange(open);
            }

            open.Clear();
        }

        return result;
    }
}
