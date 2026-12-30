namespace UnshackledWord.Domain.WebApi.Reading;

public sealed class GetChapterReadingRequest
{
    public int BookId { get; set; }
    public int Chapter { get; set; }

    /// <summary>Another own read-through instead of the active one.</summary>
    public int? PassId { get; set; }
}

public sealed class ChapterReadingResponse
{
    /// <summary>Null when the user has no active read-through yet.</summary>
    public int? PassId { get; set; }
    public string? PassName { get; set; }

    /// <summary>Read verse numbers, ascending.</summary>
    public int[] Verses { get; set; } = [];
}

public sealed class MarkChapterReadingRequest
{
    public int BookId { get; set; }
    public int Chapter { get; set; }

    /// <summary>The read-through the client shows; null = the active one, created on the first tick.</summary>
    public int? PassId { get; set; }
    public int[] Verses { get; set; } = [];

    /// <summary>true marks, false unmarks. Required, so a forgotten field never deletes progress.</summary>
    public bool? Read { get; set; }

    /// <summary>Language of the name of a newly created read-through: "de" (default) or "en".</summary>
    public string? Language { get; set; }
}

public sealed class MarkChapterReadingResponse
{
    public int? PassId { get; set; }

    /// <summary>The verses that really changed, ascending. Undo sends exactly these with the opposite <c>read</c>.</summary>
    public int[] Changed { get; set; } = [];
}

public sealed class MarkBookReadingRequest
{
    public int BookId { get; set; }

    /// <summary>Only this chapter; null = the whole book.</summary>
    public int? Chapter { get; set; }

    /// <summary>The read-through the client shows; null = the active one, created on the first tick.</summary>
    public int? PassId { get; set; }

    /// <summary>true marks, false unmarks. Required, so a forgotten field never deletes progress.</summary>
    public bool? Read { get; set; }

    /// <summary>Language of the name of a newly created read-through: "de" (default) or "en".</summary>
    public string? Language { get; set; }
}

public sealed class MarkBookReadingResponse
{
    public int? PassId { get; set; }

    /// <summary>Number of verses that really changed.</summary>
    public int Changed { get; set; }
}

/// <summary>One read-through with its progress (roadmap 0038.3).</summary>
public sealed class ReadingPassResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
    public DateTime StartedAt { get; set; }

    /// <summary>Null while the read-through is open.</summary>
    public DateTime? FinishedAt { get; set; }

    public int ReadVerses { get; set; }

    /// <summary>All verses of Elb1871 (31,169), the same for every read-through.</summary>
    public int TotalVerses { get; set; }
}

public sealed class ListReadingPassesResponse
{
    /// <summary>Oldest first.</summary>
    public List<ReadingPassResponse> Passes { get; set; } = [];
}

public sealed class GetReadingOverviewRequest
{
    public int Id { get; set; }
}

public sealed class ReadingChapterProgress
{
    public int Chapter { get; set; }

    /// <summary>First verse number, only when it is not 1 (Psalm 143 is numbered 2 to 13). The numbers have no gaps after it.</summary>
    public int? FirstVerse { get; set; }

    public int Read { get; set; }
    public int Total { get; set; }
}

public sealed class ReadingBookProgress
{
    public int BookId { get; set; }
    public int Read { get; set; }
    public int Total { get; set; }
    public List<ReadingChapterProgress> Chapters { get; set; } = [];
}

public sealed class ReadingOverviewResponse
{
    public int PassId { get; set; }
    public string Name { get; set; } = "";
    public int Read { get; set; }
    public int Total { get; set; }
    /// <summary>The chapter marked last; null in an empty read-through.</summary>
    public ReadingChapterRef? LastChapter { get; set; }

    public List<ReadingBookProgress> Books { get; set; } = [];
}

public sealed class CreateReadingPassRequest
{
    public string Name { get; set; } = "";
}

public sealed class UpdateReadingPassRequest
{
    public int Id { get; set; }
    public string? Name { get; set; }

    /// <summary>true makes it the only active one (and reopens a finished one); false is refused.</summary>
    public bool? Active { get; set; }

    /// <summary>true finishes (and deactivates) it; false reopens it without activating.</summary>
    public bool? Finished { get; set; }
}

public sealed class DeleteReadingPassRequest
{
    public int Id { get; set; }
}

public sealed class ReadingChapterRef
{
    public int BookId { get; set; }
    public int Chapter { get; set; }
}
