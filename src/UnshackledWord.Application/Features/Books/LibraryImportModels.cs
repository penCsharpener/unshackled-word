namespace UnshackledWord.Application.Features.Books;

/// <summary>A book from a file, checked and normalised like <see cref="BookData"/>; authors and publisher by name.</summary>
/// <param name="Position">Place in the file, the first one is 1.</param>
public sealed record FileBook(
    int Position,
    string Title,
    string? Subtitle,
    IReadOnlyList<AuthorData> Authors,
    PublisherData? Publisher,
    int FirstPage,
    int LastPage,
    int? Year,
    string? Edition,
    string? Description,
    IReadOnlyList<string> Isbns);

public enum LibraryMatchKind
{
    New,
    IsbnExists,
    SameBook,
    TwiceInFile,
}

/// <param name="BookId">The book that is here, for <see cref="LibraryMatchKind.IsbnExists"/> and <see cref="LibraryMatchKind.SameBook"/>.</param>
/// <param name="EarlierPosition">The book of the file it repeats, for <see cref="LibraryMatchKind.TwiceInFile"/>.</param>
public sealed record LibraryMatch(LibraryMatchKind Kind, int? BookId = null, int? EarlierPosition = null);

public sealed record FileBookMatch(FileBook Book, LibraryMatch Match);

/// <summary>What an import did, or would do. <see cref="Books"/> has every given book in the order of the file.</summary>
public sealed record LibraryImportResult(
    IReadOnlyList<FileBookMatch> Books,
    int AddedBooks,
    int AddedAuthors,
    int AddedPublishers);
