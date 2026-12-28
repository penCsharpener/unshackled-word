namespace UnshackledWord.Application.Features.Speakers;

/// <summary>Which mapping rows of a German word count, for speakers (roadmap 0041.4) and colour tags (roadmap 0044.4), pure.</summary>
public static class GermanWordLinks
{
    /// <param name="edges">The mapping rows of the word.</param>
    /// <param name="shownWords">All loaded German words: a parent that is none of them (a broken mapping row) counts as none.</param>
    /// <param name="isOwnVerse">Whether the original word stands in the verse of the German word.</param>
    /// <param name="isKnown">Whether the original word is one the caller can use.</param>
    /// <returns>The rows whose original words the German word stands for, and for an added word the German word it belongs to.</returns>
    public static (IReadOnlyList<SpeakerGermanRow> Linking, SpeakerWordKey? Parent) Of(SpeakerWordKey key, IReadOnlyList<SpeakerGermanRow> edges,
        IReadOnlySet<SpeakerWordKey> shownWords, Func<int, bool> isOwnVerse, Func<int, bool> isKnown)
    {
        var parent = edges
            .Where(e => e.IsAddedWord && e.ParentHebRefId is not null && e.ParentPosition is not null)
            .Select(e => (SpeakerWordKey?)new SpeakerWordKey(e.ParentHebRefId!.Value, e.ParentPosition!.Value))
            .FirstOrDefault(p => shownWords.Contains(p!.Value));

        // Links to words of the German word's own verse count alone: a mapping row that points into another verse counts only for a word without
        // any of them
        bool Own(SpeakerGermanRow edge) => edge.StepWordId is { } id && isOwnVerse(id);
        if (edges.Any(Own))
        {
            edges = edges.Where(Own).ToList();
        }

        bool Known(SpeakerGermanRow edge) => edge.StepWordId is { } id && isKnown(id);
        var linking = edges.Where(e => !e.IsAddedWord && Known(e)).ToList();
        if (linking.Count == 0 && parent is null)
        {
            // an added word without parent may still name the original word it was added for
            linking = edges.Where(Known).ToList();
        }

        return (linking, parent);
    }
}
