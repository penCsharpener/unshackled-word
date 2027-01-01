namespace UnshackledWord.Domain.WebApi.Books;

public sealed class ListStudyGoalsRequest
{
    /// <summary><c>open</c>, <c>finished</c> or <c>abandoned</c>; missing lists all.</summary>
    public string? State { get; set; }

    /// <summary>IANA zone of the reader, in the query string.</summary>
    public string? TimeZone { get; set; }
}

public sealed class GetStudyGoalRequest
{
    public int Id { get; set; }

    /// <summary>IANA zone of the reader, in the query string.</summary>
    public string? TimeZone { get; set; }
}

public sealed class StudyGoalIdRequest
{
    public int Id { get; set; }
}

/// <summary>A new study goal; it is open.</summary>
public sealed class CreateStudyGoalRequest
{
    public string? Name { get; set; }
    public DateOnly? DueDate { get; set; }

    /// <summary>1 to 50 books of the library, none twice.</summary>
    public List<int>? BookIds { get; set; }

    /// <summary>IANA zone of the reader, e.g. <c>Europe/Berlin</c>.</summary>
    public string? TimeZone { get; set; }
}

/// <summary>Replaces name, due date, state and the books of a goal.</summary>
public sealed class UpdateStudyGoalRequest
{
    public int Id { get; set; }
    public string? Name { get; set; }
    public DateOnly? DueDate { get; set; }

    /// <summary><c>open</c>, <c>finished</c> or <c>abandoned</c>.</summary>
    public string? State { get; set; }

    /// <summary>As for a new goal. Empty only for a closed goal that has lost all its books.</summary>
    public List<int>? BookIds { get; set; }

    /// <summary>IANA zone of the reader, see <see cref="CreateStudyGoalRequest.TimeZone"/>.</summary>
    public string? TimeZone { get; set; }
}

public sealed record StudyGoalBookResponse(int Id, string Title, string? Subtitle, IReadOnlyList<BookAuthorResponse> Authors);

/// <summary>A reading of a goal.</summary>
/// <param name="DueDate">The reading's own due date.</param>
/// <param name="DueAfterGoal">The reading is open and its own due date lies after that of the goal.</param>
public sealed record StudyGoalReadingResponse(
    int ReadingId,
    string State,
    int FromPage,
    int ToPage,
    DateOnly? DueDate,
    int PagesTotal,
    int PagesRead,
    StudyGoalBookResponse Book,
    bool DueAfterGoal);

/// <param name="Numbers">The sum over the readings, without the given-up ones. A closed goal has no speeds, forecast or due numbers.</param>
/// <param name="Readings">By title of the book; two of one book after a merge.</param>
public sealed record StudyGoalResponse(
    int Id,
    string Name,
    DateOnly DueDate,
    string State,
    DateTimeOffset CreatedAt,
    ReadingNumbersResponse Numbers,
    IReadOnlyList<StudyGoalReadingResponse> Readings);

public sealed record StudyGoalListResponse(IReadOnlyList<StudyGoalResponse> Goals);
