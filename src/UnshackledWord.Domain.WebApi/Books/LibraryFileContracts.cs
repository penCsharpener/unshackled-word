namespace UnshackledWord.Domain.WebApi.Books;

/// <summary>The file of the library (roadmap 0047.15, <c>08-library-file.md</c>). No ids, creators, dates of the entries or readers.</summary>
public sealed record LibraryFile(
    string Format,
    int FormatVersion,
    DateTime ExportedAt,
    string AppVersion,
    IReadOnlyList<LibraryFileBook> Books)
{
    public const string FormatName = "unshackled-word.library";
    public const int CurrentVersion = 1;
}

/// <summary>A book in the file of the library and in the file of a user's own data. Everything optional: the content is checked per book.</summary>
public record LibraryFileBook
{
    public string? Title { get; init; }
    public string? Subtitle { get; init; }

    /// <summary>In the order of the title page.</summary>
    public IReadOnlyList<LibraryFileAuthor?>? Authors { get; init; }

    public LibraryFilePublisher? Publisher { get; init; }
    public int FirstPage { get; init; }
    public int LastPage { get; init; }
    public int? Year { get; init; }
    public string? Edition { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string?>? Isbns { get; init; }
}

public sealed record LibraryFileAuthor(string? LastName, string? FirstName, string? Note);

public sealed record LibraryFilePublisher(string? Name, string? Place);

/// <summary>Multipart field <c>file</c>; <see cref="Preview"/> decides everything and writes nothing.</summary>
public sealed record LibraryImportResponse(
    bool Preview,
    int AddedBooks,
    int AddedAuthors,
    int AddedPublishers,
    IReadOnlyList<string> Titles,
    IReadOnlyList<LibraryImportDropped> Dropped);

/// <param name="Position">Place of the book in the file, the first one is 1.</param>
/// <param name="Title">As in the file, cut to the longest title; missing if the book has none.</param>
/// <param name="Reason"><c>isbnExists</c>, <c>sameBook</c>, <c>twiceInFile</c> or <c>invalid</c>.</param>
/// <param name="Field">For <c>invalid</c>: what is wrong.</param>
/// <param name="BookId">For <c>isbnExists</c> and <c>sameBook</c>: the book that is here.</param>
public sealed record LibraryImportDropped(int Position, string? Title, string Reason, string? Field = null, int? BookId = null);
