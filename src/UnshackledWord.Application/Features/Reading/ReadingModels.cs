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
