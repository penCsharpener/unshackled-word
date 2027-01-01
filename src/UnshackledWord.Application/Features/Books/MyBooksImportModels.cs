using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Limits of the file of a user's own data (roadmap 0047.18, <c>09-own-data-file.md</c>). The export refuses what the import would not take.</summary>
public static class MyBooksLimits
{
    public const int MaxFileBytes = 20 * 1024 * 1024;
    public const int MaxBooks = 1_000;
    public const int MaxReadings = 2_000;
    public const int MaxEntries = 50_000;
    public const int MaxGoals = 200;
    public const int MaxNotes = 10_000;

    /// <summary>How many books one file may add to the shared library.</summary>
    public const int MaxNewBooks = 300;
}

/// <param name="Position">Place in the list of the file, the first one is 1.</param>
/// <param name="Book">Position of its book in the file.</param>
public sealed record FileReading(
    int Position,
    int Key,
    int Book,
    PageRange Pages,
    DateOnly? DueDate,
    string State,
    DateOnly? ClosedOn,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ReadingEntryData> Entries,
    int SkippedEntries);

/// <param name="Readings">Keys of its readings.</param>
public sealed record FileGoal(int Position, string Name, DateOnly DueDate, string State, DateTimeOffset CreatedAt, IReadOnlyList<int> Readings);

/// <param name="Book">Position of its book in the file.</param>
public sealed record FileNote(int Position, Guid Id, int Book, BookNoteData Data, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>A checked file: only valid items, every <c>Book</c> names one of <see cref="Books"/>. <see cref="Dropped"/> has what the checks refused.</summary>
public sealed record MyBooksData(
    IReadOnlyList<FileBook> Books,
    IReadOnlyList<FileReading> Readings,
    IReadOnlyList<FileGoal> Goals,
    IReadOnlyList<FileNote> Notes,
    IReadOnlyList<MyBooksImportDropped> Dropped);

/// <summary>
/// What the user has before the import. A book is named by its id; one that will be added by minus its position in the file.
/// </summary>
/// <param name="Targets">Book position in the file to the book it means.</param>
/// <param name="ReadBooks">Books with a reading of the user, in any state.</param>
/// <param name="GoalReadings">Book to the reading a new goal would take, if that needs no new one.</param>
/// <param name="Goals">Names and due dates of the goals.</param>
/// <param name="Notes">Texts of those notes of the file the user has.</param>
/// <param name="NoteCounts">Book to the number of the user's notes on it.</param>
public sealed record MyBooksExisting(
    IReadOnlyDictionary<int, int> Targets,
    IReadOnlySet<int> ReadBooks,
    IReadOnlyDictionary<int, int> GoalReadings,
    IReadOnlyList<(string Name, DateOnly DueDate)> Goals,
    IReadOnlyDictionary<Guid, string> Notes,
    IReadOnlyDictionary<int, int> NoteCounts);

/// <summary>A reading of a new goal: one of the file that is added (<see cref="Key"/>) or one that is here (<see cref="ReadingId"/>).</summary>
public readonly record struct GoalMember(int? Key, int? ReadingId);

public sealed record AddedGoal(FileGoal Goal, IReadOnlyList<GoalMember> Members);

public sealed record MyBooksDecisions(
    IReadOnlyList<(FileReading Reading, int Book)> Readings,
    IReadOnlyList<AddedGoal> Goals,
    IReadOnlyList<(FileNote Note, int Book)> Notes,
    IReadOnlyList<MyBooksImportDropped> Dropped,
    IReadOnlyList<MyBooksImportGoalGap> IncompleteGoals);

/// <summary>What an import did, or would do. <see cref="Refusal"/> set: nothing of it, the whole file is refused.</summary>
public sealed record MyBooksImportResult(
    string? Refusal,
    IReadOnlyList<string> Titles,
    int AddedAuthors,
    int AddedPublishers,
    MyBooksDecisions Decisions);

/// <summary>A user's own data as stored.</summary>
public sealed record MyBooksStored(
    IReadOnlyList<(int Id, LibraryFileBook Book)> Books,
    IReadOnlyList<StoredReading> Readings,
    IReadOnlyList<StoredStudyGoal> Goals,
    IReadOnlyList<StoredBookNote> Notes);
