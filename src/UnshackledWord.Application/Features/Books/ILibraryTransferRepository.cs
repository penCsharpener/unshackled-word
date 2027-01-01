using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Export and import of the whole library (roadmap 0047.15 and 0047.16).</summary>
public interface ILibraryTransferRepository
{
    /// <summary>All books by title and id.</summary>
    Task<IReadOnlyList<LibraryFileBook>> ExportBooksAsync(CancellationToken token = default);

    /// <summary>
    /// Decides for every book whether it is added (<see cref="LibraryMatcher"/>) and, unless <paramref name="preview"/>, adds them with the admin as
    /// creator and writes the admin log: one transaction under the lock of the library.
    /// </summary>
    Task<LibraryImportResult> ImportAsync(int adminUserId, IReadOnlyList<FileBook> books, int dropped, bool preview,
        CancellationToken token = default);
}
