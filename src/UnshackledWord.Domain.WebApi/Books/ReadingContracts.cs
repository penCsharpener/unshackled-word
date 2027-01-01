namespace UnshackledWord.Domain.WebApi.Books;

/// <summary>The own readings (roadmap 0047.4), all of them or those in one state.</summary>
public sealed class ListReadingsRequest
{
    /// <summary><c>open</c>, <c>finished</c> or <c>abandoned</c>; empty lists all.</summary>
    public string? State { get; set; }

    /// <summary>IANA zone of the reader, see <see cref="CreateReadingRequest.TimeZone"/>; it decides what today is.</summary>
    public string? TimeZone { get; set; }
}

public sealed class ReadingIdRequest
{
    public int Id { get; set; }
}

public sealed class GetReadingRequest
{
    public int Id { get; set; }

    /// <summary>IANA zone of the reader, see <see cref="CreateReadingRequest.TimeZone"/>.</summary>
    public string? TimeZone { get; set; }
}

/// <summary>Records or replaces a page range read in a reading (roadmap 0047.5). Exactly one of <see cref="ReadOn"/> and <see cref="Before"/> true.</summary>
public sealed class ReadingEntryRequest
{
    public int Id { get; set; }

    /// <summary>Of the route; only for a replacement.</summary>
    public int EntryId { get; set; }

    public int? FromPage { get; set; }
    public int? ToPage { get; set; }

    /// <summary>The day the pages were read, not after today.</summary>
    public DateOnly? ReadOn { get; set; }

    /// <summary>"Vorher gelesen": read before tracking, not counted for the speed.</summary>
    public bool? Before { get; set; }

    /// <summary>IANA zone of the reader, see <see cref="CreateReadingRequest.TimeZone"/>.</summary>
    public string? TimeZone { get; set; }
}

public sealed class DeleteReadingEntryRequest
{
    public int Id { get; set; }
    public int EntryId { get; set; }

    /// <summary>IANA zone of the reader, in the query string.</summary>
    public string? TimeZone { get; set; }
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

/// <param name="Pages">New pages per day.</param>
/// <param name="FinishOn">Missing if there is no forecast.</param>
public sealed record ReadingSpeedResponse(double Pages, DateOnly? FinishOn);

/// <param name="PagesPerDay">Missing once the due date has passed.</param>
/// <param name="Today">The new pages of today.</param>
public sealed record ReadingDueResponse(DateOnly On, int? PagesPerDay, int Today, int OverdueDays);

/// <summary>The calculated numbers (roadmap 0047.6). Nothing of it is stored.</summary>
/// <param name="ReadingDays">Days with new pages in the window of the speed.</param>
/// <param name="NoForecast">
/// Why a speed has no <c>finishOn</c>: <c>tooFewReadingDays</c>, <c>noRecentReading</c> or <c>tooFarAhead</c>. Missing for a closed or completely read one.
/// </param>
public sealed record ReadingNumbersResponse(
    int PagesTotal,
    int PagesRead,
    int PagesRemaining,
    int ReadingDays,
    ReadingSpeedResponse? PerCalendarDay,
    ReadingSpeedResponse? PerReadingDay,
    string? NoForecast,
    ReadingDueResponse? Due);

/// <param name="ReadOn">Missing for "vorher gelesen"; then <paramref name="Before"/> is true.</param>
/// <param name="NewPages">Pages of the reader's range that no earlier entry covers.</param>
public sealed record ReadingEntryResponse(int Id, DateOnly? ReadOn, bool? Before, int FromPage, int ToPage, int NewPages);

/// <summary>One reading of the caller. <see cref="FromPage"/> and <see cref="ToPage"/> are the reader's own range.</summary>
/// <param name="Entries">Newest first, "vorher gelesen" last; not in the list.</param>
/// <param name="NextPage">Where to go on; not in the list and missing once every page is read.</param>
public sealed record ReadingResponse(
    int Id,
    string State,
    int FromPage,
    int ToPage,
    DateOnly? DueDate,
    DateOnly? ClosedOn,
    DateTimeOffset CreatedAt,
    ReadingBookResponse Book,
    ReadingNumbersResponse Numbers,
    IReadOnlyList<ReadingEntryResponse>? Entries = null,
    int? NextPage = null);

public sealed record ReadingListResponse(IReadOnlyList<ReadingResponse> Readings);

/// <summary>The caller's reading of a book: the open one, otherwise the one closed last.</summary>
public sealed record BookReadingReference(int Id, string State);
