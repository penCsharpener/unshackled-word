namespace UnshackledWord.Domain.WebApi.Speakers;

/// <summary><c>GET api/speakers/chapter/{bibleBookId}/{chapter}?level=</c> (roadmap 0041.4): Elberfelder counting, books 1..66; 404 for any other book.</summary>
public sealed class GetSpeakerChapterRequest
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }

    /// <summary>Literalness level of the German text, as in <c>chapterWords</c>; 200 (default) = base level, 0 = Elb1871 only.</summary>
    public int Level { get; set; } = 200;
}

/// <summary>Who speaks in one chapter. Words outside every range are spoken by nobody, or their speaker is open.</summary>
public sealed class GetSpeakerChapterResponse
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }

    /// <summary>
    /// Every speaker an id of this answer refers to: first those of <see cref="German"/> in the order of their first appearance, then those only the original
    /// words have, then those named only as alternative (no range of their own).
    /// </summary>
    public List<SpeakerResponse> Speakers { get; set; } = [];

    /// <summary>Ranges of German word positions, the positions of <c>chapterWords</c> at the same level.</summary>
    public List<SpeakerRangeResponse> German { get; set; } = [];

    /// <summary>Ranges of original word positions, the positions of <c>chapterOriginals</c>.</summary>
    public List<SpeakerRangeResponse> Original { get; set; } = [];

    /// <summary>
    /// The words of positions that two original words share with different speakers (roadmap 0041.6f): <see cref="Original"/> has no range for such a
    /// position. Omitted when there is none.
    /// </summary>
    public List<SpeakerSharedWordResponse>? OriginalShared { get; set; }

    /// <summary>
    /// Version of the own tags of the chapter (roadmap 0041.6), sent back with <c>PUT</c>/<c>DELETE api/speakers/tags</c>; omitted while the chapter has none.
    /// </summary>
    public string? TagVersion { get; set; }
}

public sealed class SpeakerResponse
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string NameDe { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;

    /// <summary>Omitted for Jesus, who has a colour of his own.</summary>
    public int? ColorRank { get; set; }
}

/// <summary>Consecutive words of one verse with the same speaker; <see cref="From"/> and <see cref="To"/> are word positions, both included.</summary>
public sealed class SpeakerRangeResponse
{
    public int Verse { get; set; }
    public int From { get; set; }
    public int To { get; set; }
    public int SpeakerId { get; set; }

    /// <summary>Other speakers the source names for the same words (omitted when there is none).</summary>
    public List<int>? Alternatives { get; set; }

    /// <summary><c>source</c> (speaker span of the source), <c>filled</c> (the only speaker the second source names for the verse) or <c>own</c> (our own tag).</summary>
    public string Origin { get; set; } = string.Empty;
}

/// <summary>One of the original words that share a position, addressed as in <see cref="SpeakerWordAddress"/>.</summary>
public sealed class SpeakerSharedWordResponse
{
    public int Verse { get; set; }
    public int Position { get; set; }

    /// <summary>0 = the first word of the position, 1 = the second (order of <c>chapterOriginals</c>).</summary>
    public int Occurrence { get; set; }

    public int SpeakerId { get; set; }

    /// <summary>Other speakers the source names for the word (omitted when there is none).</summary>
    public List<int>? Alternatives { get; set; }

    /// <summary>As <see cref="SpeakerRangeResponse.Origin"/>.</summary>
    public string Origin { get; set; } = string.Empty;
}
