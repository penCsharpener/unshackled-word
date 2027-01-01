namespace UnshackledWord.Application.Features.Books;

/// <summary>
/// The tables of the shared library (roadmap 0047, migration 0092). Every write is one transaction that checks <see cref="LibraryRules.CanEdit"/> on the
/// locked row and, for a maintainer changing somebody else's entry, appends the admin log.
/// </summary>
public interface ILibraryRepository
{
    /// <summary>Books by title. <paramref name="query"/> null lists all.</summary>
    Task<LibraryBookPage> ListBooksAsync(string? query, int page, CancellationToken token = default);

    Task<LibraryBook?> GetBookAsync(int id, CancellationToken token = default);

    Task<LibraryBook?> GetBookByIsbnAsync(string isbn13, CancellationToken token = default);

    Task<LibraryWrite<LibraryBook>> CreateBookAsync(LibraryCaller caller, BookData data, CancellationToken token = default);

    Task<LibraryWrite<LibraryBook>> UpdateBookAsync(int id, LibraryCaller caller, BookData data, CancellationToken token = default);

    Task<LibraryWrite<LibraryBook>> DeleteBookAsync(int id, LibraryCaller caller, CancellationToken token = default);

    /// <summary>At most <see cref="LibraryRules.MaxNameHits"/>.</summary>
    Task<IReadOnlyList<LibraryAuthor>> ListAuthorsAsync(string? query, CancellationToken token = default);

    Task<LibraryWrite<LibraryAuthor>> CreateAuthorAsync(LibraryCaller caller, AuthorData data, CancellationToken token = default);

    Task<LibraryWrite<LibraryAuthor>> UpdateAuthorAsync(int id, LibraryCaller caller, AuthorData data, CancellationToken token = default);

    Task<LibraryWrite<LibraryAuthor>> DeleteAuthorAsync(int id, LibraryCaller caller, CancellationToken token = default);

    /// <summary>At most <see cref="LibraryRules.MaxNameHits"/>.</summary>
    Task<IReadOnlyList<LibraryPublisher>> ListPublishersAsync(string? query, CancellationToken token = default);

    Task<LibraryWrite<LibraryPublisher>> CreatePublisherAsync(LibraryCaller caller, PublisherData data, CancellationToken token = default);

    Task<LibraryWrite<LibraryPublisher>> UpdatePublisherAsync(int id, LibraryCaller caller, PublisherData data, CancellationToken token = default);

    Task<LibraryWrite<LibraryPublisher>> DeletePublisherAsync(int id, LibraryCaller caller, CancellationToken token = default);

    /// <summary>
    /// Merge of duplicates (roadmap 0047.9), maintainers only: <paramref name="id"/> is deleted, <paramref name="intoId"/> remains and is returned.
    /// One transaction with the admin log.
    /// </summary>
    Task<LibraryWrite<LibraryBook>> MergeBooksAsync(int id, int intoId, LibraryCaller caller, CancellationToken token = default);

    Task<LibraryWrite<LibraryAuthor>> MergeAuthorsAsync(int id, int intoId, LibraryCaller caller, CancellationToken token = default);

    Task<LibraryWrite<LibraryPublisher>> MergePublishersAsync(int id, int intoId, LibraryCaller caller, CancellationToken token = default);

    /// <summary>Numbers only, never who reads; null when one of the two entries does not exist.</summary>
    Task<LibraryMergeNumbers?> PreviewMergeAsync(LibraryEntryKind kind, int id, int intoId, CancellationToken token = default);

    /// <summary>All authors by name, <see cref="LibraryRules.PageSize"/> per page.</summary>
    Task<LibraryNamePage<LibraryAuthor>> PageAuthorsAsync(string? query, int page, CancellationToken token = default);

    Task<LibraryNamePage<LibraryPublisher>> PagePublishersAsync(string? query, int page, CancellationToken token = default);
}
