namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>One asked word of <c>gaps</c> or <c>uncertain</c> with its reader verse.</summary>
public sealed record SpeakerRunWordRow
{
    public int HebRefId { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public short Occurrence { get; set; }
}

/// <summary>A word of an answered item; <see cref="Pending"/> while the item is not decided.</summary>
public sealed record SpeakerAnsweredWordRow
{
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public short Occurrence { get; set; }
    public bool Pending { get; set; }
}

/// <summary>A German word of <c>Elb1871Words</c>.</summary>
public sealed record SpeakerRunGermanRow
{
    public int HebRefId { get; set; }
    public string Text { get; set; } = string.Empty;
}

/// <summary>Reads of a <c>speaker-tag</c> run (roadmap 0041.8a); words and STEP values come from the existing repositories.</summary>
public interface ISpeakerRunDataRepository
{
    /// <summary>The asked words of <c>gaps</c> or <c>uncertain</c> in Bible order; <paramref name="bibleBookId"/> null = the whole Bible.</summary>
    Task<IReadOnlyList<SpeakerRunWordRow>> GetAskedWordsAsync(string selection, int? bibleBookId, bool askAgain, CancellationToken token = default);

    /// <summary>The reader verses with German text between both ends, in order.</summary>
    Task<IReadOnlyList<int>> GetVersesAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default);

    /// <summary>The German words of the verses, in text order.</summary>
    Task<IReadOnlyList<SpeakerRunGermanRow>> GetGermanWordsAsync(IReadOnlyCollection<int> hebRefIds, CancellationToken token = default);

    /// <summary>The words of pending and rejected items and of <c>unknown</c> ones in the STEP verses.</summary>
    Task<IReadOnlyList<SpeakerAnsweredWordRow>> GetAnsweredWordsAsync(IReadOnlyCollection<int> lxxRefIds, CancellationToken token = default);

    /// <summary>Words per speaker and STEP chapter of a book, from source and confirmed tags.</summary>
    Task<IReadOnlyList<SpeakerChapterCount>> GetChapterSpeakersAsync(int bibleBookId, CancellationToken token = default);

    Task<IReadOnlyList<SpeakerRow>> GetSpeakersAsync(CancellationToken token = default);
}
