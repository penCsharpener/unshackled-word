namespace UnshackledWord.Application.Features.Reading;

public enum ReadingStatus
{
    Ok,

    /// <summary>The read-through does not exist or belongs to somebody else.</summary>
    PassNotFound,

    /// <summary>A finished read-through is not changed any more.</summary>
    PassFinished,

    /// <summary>At least one verse is not in Elb1871; nothing was written.</summary>
    UnknownVerse,
}

public sealed record ReadingChapter(int? PassId, string? PassName, IReadOnlyList<int> HebRefIds);

public sealed record ReadingMarkResult(ReadingStatus Status, int? PassId, IReadOnlyList<int> ChangedHebRefIds)
{
    public static ReadingMarkResult Refused(ReadingStatus status) => new(status, null, []);
}

/// <summary>A read-through with its counts; the totals always come from <c>Elb1871Verses</c>.</summary>
public sealed record ReadingPass(int Id, string Name, bool IsActive, DateTime StartedAt, DateTime? FinishedAt, int ReadVerses, int TotalVerses);

/// <summary>Verses of one chapter, read and in total.</summary>
public sealed record ReadingChapterCount(int BookId, int Chapter, int Read, int Total, int FirstVerse = 1);

/// <summary><c>LastHebRefId</c>: the verse marked last, null in an empty read-through ("Weiterlesen" starts in its chapter).</summary>
public sealed record ReadingOverview(ReadingPass Pass, IReadOnlyList<ReadingChapterCount> Chapters, int? LastHebRefId = null);

/// <summary>What <c>PATCH</c> changes; null fields stay as they are.</summary>
public sealed record ReadingPassChange(string? Name, bool? Active, bool? Finished);
