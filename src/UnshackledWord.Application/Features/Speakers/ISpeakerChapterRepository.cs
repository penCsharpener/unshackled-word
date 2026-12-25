namespace UnshackledWord.Application.Features.Speakers;

/// <summary>
/// One mapping edge of a German word of the chapter text (or the bare word when it has none). <see cref="ParentHebRefId"/>/<see cref="ParentPosition"/>
/// name the German word an added word belongs to.
/// </summary>
public sealed class SpeakerGermanRow
{
    public int HebRefId { get; set; }
    public int Position { get; set; }
    public int? StepWordId { get; set; }
    public bool IsAddedWord { get; set; }
    public int? ParentHebRefId { get; set; }
    public int? ParentPosition { get; set; }
}

/// <summary>A STEP word and its row of <c>SpeakerSourceWords</c>; <see cref="Origin"/> null = no row, the narrator.</summary>
public sealed class SpeakerStepValueRow
{
    public int StepWordId { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public int? SpeakerId { get; set; }
    public int[]? AltSpeakerIds { get; set; }
    public string? Origin { get; set; }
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
