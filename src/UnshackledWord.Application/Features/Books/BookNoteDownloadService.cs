using System.Text;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

public sealed record BookNoteFile(byte[] Content, string FileName)
{
    /// <summary>Without the content: it is private and stays out of logs.</summary>
    public override string ToString() => $"{nameof(BookNoteFile)} ({Content?.Length} bytes)";
}

/// <summary>The download of the own notes on one book (roadmap 0047.14).</summary>
public sealed class BookNoteDownloadService
{
    private readonly ILibraryRepository _library;
    private readonly IBookNoteRepository _notes;

    public BookNoteDownloadService(ILibraryRepository library, IBookNoteRepository notes)
    {
        _library = library;
        _notes = notes;
    }

    /// <summary>404 without own notes, also when the book does not exist.</summary>
    public async Task<LibraryOutcome<BookNoteFile>> BuildAsync(int userId, int? bookId, string? language, CancellationToken token = default)
    {
        if (bookId is not { } id) return LibraryOutcome<BookNoteFile>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook);

        var notes = await _notes.ListAsync(userId, id, token);
        var book = notes.Count == 0 ? null : await _library.GetBookAsync(id, token);
        if (book is null) return LibraryOutcome<BookNoteFile>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);

        var content = new UTF8Encoding(false).GetBytes(BookNotesMarkdown.Build(book, notes, language));

        return LibraryOutcome<BookNoteFile>.Ok(new BookNoteFile(content, BookNotesMarkdown.FileName(book.Data.Title, language)));
    }
}
