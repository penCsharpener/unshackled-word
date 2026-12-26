namespace UnshackledWord.Application.Features.Speakers;

/// <summary>One STEP word of a book for the speaker alignment; chapter and verse are in the counting of the original (Hebrew: AltChapter/AltVerse where STEP has them).</summary>
public sealed record SpeakerStepWord(int Id, int LxxRefId, int Position, int Occurrence, int Chapter, int Verse, string Text);

/// <summary>One row of <c>SpeakerSourceWords</c>; <see cref="Occurrence"/> numbers STEP words sharing reference and position from 0, <see cref="Origin"/> is a <see cref="SpeakerOrigins"/> value.</summary>
public sealed record SpeakerSourceRow(int LxxRefId, int Position, int Occurrence, int? SpeakerId, IReadOnlyList<int> AltSpeakerIds, string Origin);

/// <summary>The commit of one downloaded source (<c>SpeakerImports</c>).</summary>
public sealed record SpeakerImportMarker(string Source, string Commit);

/// <summary>The counts of one book of the import report (<c>SpeakerImportBooks</c>, roadmap 0041.7).</summary>
public sealed record SpeakerImportBook(int BibleBookId, int SourceWords, int Aligned, int WithSpeaker, int Filled, int Open, int SpansKept, int SpansCorrected,
    int SpansOpened);

public static class SpeakerOrigins
{
    public const string Span = "span";
    public const string Verse = "verse";
    public const string Open = "open";
}

/// <summary>Dapper access for the speaker cache <c>SpeakerSourceWords</c>/<c>SpeakerImports</c> (migration 0082, roadmap 0041.3).</summary>
public interface ISpeakerSourceRepository
{
    /// <summary>Every source name of <c>SpeakerSourceNames</c> and its speaker id.</summary>
    Task<IReadOnlyDictionary<string, int>> GetSpeakerIdsBySourceNameAsync(CancellationToken token = default);

    /// <summary>The STEP words of one book in text order: Hebrew for books 1 to 39, Greek from 40.</summary>
    Task<IReadOnlyList<SpeakerStepWord>> GetStepWordsAsync(int bibleBookId, CancellationToken token = default);

    /// <summary>True when the cache was built before.</summary>
    Task<bool> HasImportAsync(CancellationToken token = default);

    /// <summary>Replaces the stored counts of the import report.</summary>
    Task ReplaceReportAsync(IReadOnlyList<SpeakerImportBook> books, CancellationToken token = default);

    /// <summary>
    /// Truncates and reloads the cache and records the commits, in one transaction. Writes nothing when rows and commits are already the stored ones;
    /// returns whether it wrote.
    /// </summary>
    Task<bool> ReplaceAsync(IReadOnlyList<SpeakerSourceRow> rows, IReadOnlyList<SpeakerImportMarker> imports, CancellationToken token = default);
}
