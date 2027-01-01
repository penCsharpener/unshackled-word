namespace UnshackledWord.Domain.WebApi.Books;

/// <summary>The own readings (roadmap 0047.4), all of them or those in one state.</summary>
public sealed class ListReadingsRequest
{
    /// <summary><c>open</c>, <c>finished</c> or <c>abandoned</c>; empty lists all.</summary>
    public string? State { get; set; }
}

public sealed class ReadingIdRequest
{
    public int Id { get; set; }
}

/// <summary>Starts reading a book of the library, or marks one as read that was never started.</summary>
public sealed class CreateReadingRequest
{
    public int BookId { get; set; }

    /// <summary>First and last page to read; default: those of the book.</summary>
    public int? FromPage { get; set; }

    public int? ToPage { get; set; }
    public DateOnly? DueDate { get; set; }

    /// <summary><c>open</c> (default) or <c>finished</c>.</summary>
    public string? State { get; set; }

    /// <summary>IANA zone of the reader, e.g. <c>Europe/Berlin</c>; it decides which day a reading is closed on.</summary>
    public string? TimeZone { get; set; }
}

/// <summary>Replaces page range, due date and state of a reading.</summary>
public sealed class UpdateReadingRequest
{
    public int Id { get; set; }
    public int? FromPage { get; set; }
    public int? ToPage { get; set; }

    /// <summary>Null removes the due date.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary><c>open</c>, <c>finished</c> (marked as read) or <c>abandoned</c> (given up).</summary>
    public string? State { get; set; }

    /// <summary>IANA zone of the reader, see <see cref="CreateReadingRequest.TimeZone"/>.</summary>
    public string? TimeZone { get; set; }
}

/// <summary>The book of a reading, with its page range as the library has it today.</summary>
public sealed record ReadingBookResponse(
    int Id,
    string Title,
    string? Subtitle,
    IReadOnlyList<BookAuthorResponse> Authors,
    int FirstPage,
    int LastPage);

/// <summary>One reading of the caller. <see cref="FromPage"/> and <see cref="ToPage"/> are the reader's own range.</summary>
public sealed record ReadingResponse(
    int Id,
    string State,
    int FromPage,
    int ToPage,
    DateOnly? DueDate,
    DateOnly? ClosedOn,
    DateTimeOffset CreatedAt,
    ReadingBookResponse Book);

public sealed record ReadingListResponse(IReadOnlyList<ReadingResponse> Readings);

/// <summary>The caller's reading of a book: the open one, otherwise the one closed last.</summary>
public sealed record BookReadingReference(int Id, string State);
