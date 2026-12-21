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
