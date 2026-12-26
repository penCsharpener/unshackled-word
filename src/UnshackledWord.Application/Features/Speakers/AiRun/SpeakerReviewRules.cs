namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>The stale and write rules of the review of AI items (roadmap 0041.8c, 05b-ai-review.md "Decisions"), pure.</summary>
public static class SpeakerReviewRules
{
    /// <summary>The current values of the words of an item, in its order; words that are gone are left out.</summary>
    public static List<SpeakerStepValueRow> Words(SpeakerRunItemRecord item, IReadOnlyList<SpeakerStepValueRow> chapter)
    {
        var byRef = chapter.DistinctBy(SpeakerProposalRules.Ref).ToDictionary(SpeakerProposalRules.Ref);
        return item.Words.Select(w => byRef.GetValueOrDefault(new SpeakerWordRef(w.LxxRefId, w.Position, w.Occurrence)))
            .OfType<SpeakerStepValueRow>()
            .ToList();
    }

    /// <summary>A word of the item is gone, changed, re-imported or has got a confirmed tag since the answer.</summary>
    public static bool IsStale(SpeakerRunItemRecord item, IReadOnlyList<SpeakerStepValueRow> chapter)
    {
        var words = Words(item, chapter);
        return words.Count != item.Words.Count || SpeakerProposalRules.BaseHash(words) != item.BaseHash;
    }

    /// <summary>
    /// The tag changes of accepting (source <c>ai</c>) or changing (source <c>human</c>) an item; null = stale, nothing may be written. A confirmed tag
    /// makes the item stale, so a word a person has decided is never overwritten.
    /// </summary>
    public static List<SpeakerTagChange>? Changes(SpeakerRunItemRecord item, IReadOnlyList<SpeakerStepValueRow> chapter, int? speakerId, string source)
    {
        var words = Words(item, chapter);
        return IsStale(item, chapter) || words.Any(w => w.HasTag) ? null : SpeakerTagRules.Set(words, speakerId, source);
    }
}
