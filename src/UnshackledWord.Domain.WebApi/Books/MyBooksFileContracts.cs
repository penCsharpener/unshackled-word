using System.Text.Json.Serialization;

namespace UnshackledWord.Domain.WebApi.Books;

/// <summary>
/// The file of a user's own data (roadmap 0047.17, <c>09-own-data-file.md</c>). <c>key</c> counts inside the file; there are no ids of the
/// installation and nothing about the account, only notes keep their own id.
/// </summary>
public sealed record MyBooksFile(
    string Format,
    int FormatVersion,
    DateTime ExportedAt,
    string AppVersion,
    IReadOnlyList<MyBooksFileBook> Books,
    IReadOnlyList<MyBooksFileReading> Readings,
    IReadOnlyList<MyBooksFileGoal> Goals,
    IReadOnlyList<MyBooksFileNote> Notes)
{
    public const string FormatName = "unshackled-word.my-books";
    public const int CurrentVersion = 1;
}

public sealed record MyBooksFileBook : LibraryFileBook
{
    [JsonPropertyOrder(-1)]
    public int Key { get; init; }
}

/// <param name="Book">Key of the book.</param>
public sealed record MyBooksFileReading(
    int Key,
    int Book,
    int FromPage,
    int ToPage,
    DateOnly? DueDate,
    string State,
    DateOnly? ClosedOn,
    DateTimeOffset CreatedAt,
    IReadOnlyList<MyBooksFileEntry> Entries);

/// <param name="ReadOn">Null is "read before".</param>
public sealed record MyBooksFileEntry(DateOnly? ReadOn, int FromPage, int ToPage);

/// <param name="Readings">Keys of the readings.</param>
public sealed record MyBooksFileGoal(string Name, DateOnly DueDate, string State, DateTimeOffset CreatedAt, IReadOnlyList<int> Readings);

public sealed record MyBooksFileNote(
    Guid Id,
    int Book,
    int? FromPage,
    int? ToPage,
    int? Line,
    string BodyMarkdown,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>What an import of the own data did, or would do.</summary>
/// <param name="AddedBooks">Books added to the shared library; <paramref name="Titles"/> names them.</param>
/// <param name="SkippedEntries">Invalid entries of added readings.</param>
public sealed record MyBooksImportResponse(
    bool Preview,
    int AddedBooks,
    int AddedAuthors,
    int AddedPublishers,
    IReadOnlyList<string> Titles,
    int AddedReadings,
    int AddedEntries,
    int SkippedEntries,
    int AddedGoals,
    int AddedNotes,
    IReadOnlyList<MyBooksImportDropped> Dropped,
    IReadOnlyList<MyBooksImportGoalGap> IncompleteGoals);

/// <param name="Part"><c>book</c>, <c>reading</c>, <c>goal</c> or <c>note</c>.</param>
/// <param name="Position">Place in the list of that part in the file, the first one is 1.</param>
/// <param name="Title">Title of the book, or name of the goal; missing if there is none.</param>
/// <param name="Reason">
/// <c>readingExists</c>, <c>secondOpenReading</c>, <c>goalExists</c>, <c>goalWithoutBooks</c>, <c>noteExists</c>, <c>noteDiffers</c>,
/// <c>bookInvalid</c> or <c>invalid</c>.
/// </param>
/// <param name="Field">For <c>invalid</c> and <c>bookInvalid</c>: what is wrong.</param>
public sealed record MyBooksImportDropped(string Part, int Position, string? Title, string Reason, string? Field = null);

/// <summary>An added goal that lacks some of its books.</summary>
public sealed record MyBooksImportGoalGap(int Position, string Name, int Missing);
