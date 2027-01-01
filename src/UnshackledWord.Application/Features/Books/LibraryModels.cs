namespace UnshackledWord.Application.Features.Books;

/// <summary>The editable fields of a book, already validated and normalised: texts trimmed, empty optional texts null, <see cref="Isbns"/> distinct
/// 13 digits, sorted; <see cref="AuthorIds"/> in the order of the title page.</summary>
public sealed record BookData(
    string Title,
    string? Subtitle,
    IReadOnlyList<int> AuthorIds,
    int? PublisherId,
    int FirstPage,
    int LastPage,
    int? Year,
    string? Edition,
    string? Description,
    IReadOnlyList<string> Isbns);

public sealed record AuthorData(string LastName, string? FirstName, string? Note);

public sealed record PublisherData(string Name, string? Place);

public sealed record LibraryAuthorName(int Id, string LastName, string? FirstName, string? Note);

public sealed record LibraryPublisherName(int Id, string Name, string? Place);

/// <summary>One stored book with its authors in order.</summary>
public sealed record LibraryBook(
    int Id,
    BookData Data,
    IReadOnlyList<LibraryAuthorName> Authors,
    LibraryPublisherName? Publisher,
    int CreatedByUserId);

public sealed record LibraryBookPage(IReadOnlyList<LibraryBook> Books, int Total);

public sealed record LibraryAuthor(int Id, AuthorData Data, int CreatedByUserId, int BookCount);

public sealed record LibraryPublisher(int Id, PublisherData Data, int CreatedByUserId, int BookCount);

public enum LibraryWriteStatus
{
    Ok,
    NotFound,
    Forbidden,
    IsbnInUse,
    NameExists,
    InUse,
    UnknownAuthor,
    UnknownPublisher,
    SameEntry,
    PagesDiffer,
    BothReading,
}

public enum LibraryEntryKind
{
    Book,
    Author,
    Publisher,
}

/// <summary>What a merge would move (<see cref="Books"/> for authors and publishers, else <see cref="Readings"/>, <see cref="Isbns"/> and
/// <see cref="Notes"/>, a count only) and why it would be refused (<see cref="Refusal"/>, Ok when it would not).</summary>
public sealed record LibraryMergeNumbers(int? Books, int? Readings, int? Isbns, LibraryWriteStatus Refusal = LibraryWriteStatus.Ok,
    int? Notes = null);

public sealed record LibraryNamePage<T>(IReadOnlyList<T> Entries, int Total);

/// <summary>The book that already holds an ISBN.</summary>
public sealed record LibraryIsbnConflict(string Isbn13, int BookId, string Title);

/// <param name="Entry">The stored entry after a create or update.</param>
/// <param name="ExistingId">The entry that has the name already (<see cref="LibraryWriteStatus.NameExists"/>).</param>
public sealed record LibraryWrite<T>(LibraryWriteStatus Status, T? Entry = default, LibraryIsbnConflict? Conflict = null, int? ExistingId = null);
