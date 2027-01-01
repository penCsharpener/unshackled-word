namespace UnshackledWord.Domain.WebApi.Books;

/// <summary>Search of the shared book library (roadmap 0047.2).</summary>
public sealed class ListBooksRequest
{
    /// <summary>Part of the title, subtitle, author, publisher or ISBN; empty lists all books.</summary>
    public string? Query { get; set; }

    /// <summary>Starts at 1.</summary>
    public int? Page { get; set; }
}

public sealed class BookIdRequest
{
    public int Id { get; set; }
}

public sealed class BookIsbnRequest
{
    public string Isbn { get; set; } = string.Empty;
}

public class SaveBookRequest
{
    public string? Title { get; set; }
    public string? Subtitle { get; set; }

    /// <summary>At least one, in the order of the title page.</summary>
    public List<int>? AuthorIds { get; set; }

    public int? PublisherId { get; set; }
    public int FirstPage { get; set; }
    public int LastPage { get; set; }
    public int? Year { get; set; }
    public string? Edition { get; set; }
    public string? Description { get; set; }

    /// <summary>ISBN-10 or ISBN-13, hyphens and spaces allowed; blank entries are ignored.</summary>
    public List<string>? Isbns { get; set; }
}

public sealed class UpdateBookRequest : SaveBookRequest
{
    public int Id { get; set; }
}

public sealed record BookAuthorResponse(int Id, string LastName, string? FirstName, string? Note);

public sealed record BookPublisherResponse(int Id, string Name, string? Place);

/// <summary>A book of the library. Who created it is never sent; <see cref="CanEdit"/> says whether the caller may change it.</summary>
public sealed record BookResponse(
    int Id,
    string Title,
    string? Subtitle,
    IReadOnlyList<BookAuthorResponse> Authors,
    BookPublisherResponse? Publisher,
    int FirstPage,
    int LastPage,
    int? Year,
    string? Edition,
    string? Description,
    IReadOnlyList<string> Isbns,
    bool CanEdit)
{
    /// <summary>The caller's own reading; only sent for a single book asked by its id.</summary>
    public BookReadingReference? Reading { get; init; }
}

public sealed record BookListResponse(IReadOnlyList<BookResponse> Books, int Total, int Page, int PageSize);

/// <summary>Search of the authors and publishers for the dropdowns.</summary>
public sealed class LibraryNameQueryRequest
{
    public string? Query { get; set; }
}

public sealed class LibraryIdRequest
{
    public int Id { get; set; }
}

public class SaveAuthorRequest
{
    public string? LastName { get; set; }
    public string? FirstName { get; set; }

    /// <summary>Tells people of the same name apart, e.g. "1703–1758".</summary>
    public string? Note { get; set; }
}

public sealed class UpdateAuthorRequest : SaveAuthorRequest
{
    public int Id { get; set; }
}

public class SavePublisherRequest
{
    public string? Name { get; set; }
    public string? Place { get; set; }
}

public sealed class UpdatePublisherRequest : SavePublisherRequest
{
    public int Id { get; set; }
}

public sealed record AuthorResponse(int Id, string LastName, string? FirstName, string? Note, int BookCount, bool CanEdit);

public sealed record AuthorListResponse(IReadOnlyList<AuthorResponse> Authors);

public sealed record PublisherResponse(int Id, string Name, string? Place, int BookCount, bool CanEdit);

public sealed record PublisherListResponse(IReadOnlyList<PublisherResponse> Publishers);

/// <summary>The maintainer list of all authors or publishers (roadmap 0047.9).</summary>
public sealed class LibraryPageRequest
{
    /// <summary>Part of the name; empty lists all.</summary>
    public string? Query { get; set; }

    /// <summary>Starts at 1.</summary>
    public int? Page { get; set; }
}

public sealed record AuthorPageResponse(IReadOnlyList<AuthorResponse> Authors, int Total, int Page, int PageSize);

public sealed record PublisherPageResponse(IReadOnlyList<PublisherResponse> Publishers, int Total, int Page, int PageSize);

/// <summary><see cref="Id"/> (from the route) is deleted, <see cref="IntoId"/> remains. The preview takes <see cref="IntoId"/> from the query.</summary>
public sealed class MergeLibraryEntryRequest
{
    public int Id { get; set; }
    public int IntoId { get; set; }
}

/// <summary>What a merge would move: <see cref="Books"/> for authors and publishers, <see cref="Readings"/>, <see cref="Isbns"/> and <see cref="Notes"/>
/// (how many, never whose) for books.
/// <see cref="Code"/> is set when the merge would be refused.</summary>
public sealed record MergePreviewResponse(int? Books, int? Readings, int? Isbns, int? Notes, string? Code);

public sealed record LibraryBookReference(int Id, string Title);

/// <summary>Why a library request is refused.</summary>
public sealed class LibraryProblem
{
    public required string Code { get; init; }

    /// <summary><c>isbnInUse</c>: the ISBN, as 13 digits.</summary>
    public string? Isbn { get; init; }

    /// <summary><c>isbnInUse</c>: the book that holds the ISBN.</summary>
    public LibraryBookReference? Book { get; init; }

    /// <summary><c>authorExists</c>, <c>publisherExists</c>: the entry with this name. <c>openReadingExists</c>: the open reading.</summary>
    public int? ExistingId { get; init; }
}
