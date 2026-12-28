namespace UnshackledWord.Application.Features.Speakers;

/// <summary>
/// One mapping edge of a German word of the chapter text (or the bare word when it has none). <see cref="ParentHebRefId"/>/<see cref="ParentPosition"/>
/// name the German word an added word belongs to.
/// </summary>
public sealed class SpeakerGermanRow
{
    public int HebRefId { get; set; }
    public int Position { get; set; }

    /// <summary>The position of the word in the unrevised Elb1871; null for a word that only a revision has.</summary>
    public int? BasePosition { get; set; }

    /// <summary>The German word as shown; only the consistency report reads it.</summary>
    public string Text { get; set; } = string.Empty;

    public int? StepWordId { get; set; }
    public bool IsAddedWord { get; set; }
    public int? ParentHebRefId { get; set; }
    public int? ParentPosition { get; set; }
}

/// <summary>
/// A STEP word with its row of <c>SpeakerSourceWords</c> (<see cref="Origin"/> null = no row, the narrator) and its confirmed row of
/// <c>SpeakerWordTags</c> (<see cref="HasTag"/>; <see cref="TagSpeakerId"/> null = the narrator).
/// </summary>
public sealed record SpeakerStepValueRow
{
    public int StepWordId { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public int? SpeakerId { get; set; }
    public int[]? AltSpeakerIds { get; set; }
    public string? Origin { get; set; }
    public string Text { get; set; } = string.Empty;
    public short Occurrence { get; set; }
    public bool HasTag { get; set; }
    public int? TagSpeakerId { get; set; }
    public string? TagWordHash { get; set; }
    public string? TagSource { get; set; }
}

public sealed class SpeakerRow
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string NameDe { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public int? ColorRank { get; set; }
}

/// <summary>Reads for the speakers of one chapter (roadmap 0041.4).</summary>
public interface ISpeakerChapterRepository
{
    /// <summary>
    /// The German words of the chapter at a literalness level, with the last verse before and the first verse after it (same book), in text order.
    /// Words and positions are those of <c>chapterWords</c>, the mapping is the one of the shown variant.
    /// </summary>
    Task<IReadOnlyList<SpeakerGermanRow>> GetGermanRowsAsync(int bibleBookId, int chapter, int level, CancellationToken token = default);

    Task<IReadOnlyList<SpeakerStepValueRow>> GetStepValuesAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds, CancellationToken token = default);

    Task<IReadOnlyList<SpeakerRow>> GetSpeakersAsync(IReadOnlyCollection<int> ids, CancellationToken token = default);
}
