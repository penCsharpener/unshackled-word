namespace UnshackledWord.Application.Features.Books;

/// <summary>Export and import of one user's own data (roadmap 0047.17 and 0047.18). Every statement is bound to that user.</summary>
public interface IMyBooksRepository
{
    /// <summary>All readings, goals and notes of the user with their books, as of one moment.</summary>
    Task<MyBooksStored> ExportAsync(int userId, CancellationToken token = default);

    /// <summary>
    /// Decides with <see cref="MyBooksPlanner"/> and, unless <paramref name="preview"/>, writes: one transaction under the lock of the library.
    /// </summary>
    Task<MyBooksImportResult> ImportAsync(int userId, MyBooksData data, bool preview, CancellationToken token = default);
}
