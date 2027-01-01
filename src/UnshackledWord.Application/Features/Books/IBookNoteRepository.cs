using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Notes on library books (roadmap 0047.13, migration 0093). Every method takes the user and sees only that user's notes.</summary>
public interface IBookNoteRepository
{
    /// <summary>Notes without a page first, then by page, line (without a line first), last page and creation.</summary>
    Task<IReadOnlyList<StoredBookNote>> ListAsync(int userId, int bookId, CancellationToken token = default);

    /// <summary>The books the user has notes on, by title.</summary>
    Task<IReadOnlyList<BookWithNotesResponse>> ListBooksAsync(int userId, CancellationToken token = default);

    Task<BookNoteWrite> CreateAsync(int userId, int bookId, BookNoteData note, CancellationToken token = default);

    /// <summary>Refused as <see cref="BookNoteWriteStatus.Changed"/> unless the stored note still has <paramref name="loadedUpdatedAt"/>.</summary>
    Task<BookNoteWrite> UpdateAsync(int userId, Guid id, BookNoteData note, DateTimeOffset loadedUpdatedAt, CancellationToken token = default);

    /// <summary>False if the user has no such note.</summary>
    Task<bool> DeleteAsync(int userId, Guid id, CancellationToken token = default);
}
