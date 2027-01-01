namespace UnshackledWord.Domain.WebApi.Books;

/// <summary>Own notes on one book (roadmap 0047.13).</summary>
public sealed class ListBookNotesRequest
{
    /// <summary>In the query string, required.</summary>
    public int? BookId { get; set; }
}

/// <summary>Download of the own notes on one book as Markdown (roadmap 0047.14).</summary>
public sealed class BookNotesMarkdownRequest
{
    /// <summary>In the query string, required.</summary>
    public int? BookId { get; set; }

    /// <summary>Language of the headings, <c>de</c> (default) or <c>en</c>.</summary>
    public string? Language { get; set; }
}

public sealed class BookNoteIdRequest
{
    public Guid Id { get; set; }
}

/// <summary>Reference and text of a note. Without a page it is about the whole book.</summary>
public abstract class SaveBookNoteRequest
{
    /// <summary>1 to 10,000; may lie outside the pages of the book.</summary>
    public int? FromPage { get; set; }

    /// <summary>Only with a page, after it. Missing for a single page.</summary>
    public int? ToPage { get; set; }

    /// <summary>Only with a page, 1 to 200; the line on <see cref="FromPage"/>.</summary>
    public int? Line { get; set; }

    /// <summary>1 to 20,000 characters.</summary>
    public string? BodyMarkdown { get; set; }
}

public sealed class CreateBookNoteRequest : SaveBookNoteRequest
{
    public int? BookId { get; set; }
}

/// <summary>Replaces reference and text; the book of a note does not change.</summary>
public sealed class UpdateBookNoteRequest : SaveBookNoteRequest
{
    public Guid Id { get; set; }

    /// <summary><see cref="BookNoteResponse.UpdatedAt"/> as it was loaded, unchanged (it has microseconds).</summary>
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <param name="BodyMarkdown">As written, for editing.</param>
/// <param name="BodyLinked">With scripture references as links to the reader, for showing.</param>
/// <param name="UpdatedAt">Sent back with a change.</param>
public sealed record BookNoteResponse(
    Guid Id,
    int BookId,
    int? FromPage,
    int? ToPage,
    int? Line,
    string BodyMarkdown,
    string BodyLinked,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <param name="Notes">Without a page first, then by page, line, last page and creation.</param>
public sealed record BookNoteListResponse(IReadOnlyList<BookNoteResponse> Notes);

/// <param name="Notes">How many notes the caller has on the book.</param>
public sealed record BookWithNotesResponse(int Id, string Title, string? Subtitle, IReadOnlyList<BookAuthorResponse> Authors, int Notes);

/// <param name="Books">By title.</param>
public sealed record BooksWithNotesResponse(IReadOnlyList<BookWithNotesResponse> Books);
