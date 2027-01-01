using FluentValidation.Results;
using UnshackledWord.Domain.Models.Publications;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Books of the shared library (roadmap 0047.2).</summary>
public sealed class BookService
{
    private readonly ILibraryRepository _repository;
    private readonly IReadingRepository _readings;
    private readonly SaveBookRequestValidator _validator;

    public BookService(ILibraryRepository repository, IReadingRepository readings, TimeProvider time)
    {
        _repository = repository;
        _readings = readings;
        _validator = new SaveBookRequestValidator(time);
    }

    public async Task<BookListResponse> ListAsync(LibraryCaller caller, string? query, int? page, CancellationToken token = default)
    {
        var number = Math.Clamp(page ?? 1, 1, 1_000_000);
        var found = await _repository.ListBooksAsync(LibraryText.Clean(query), number, token);

        return new BookListResponse(found.Books.Select(b => ToResponse(b, caller)).ToList(), found.Total, number, LibraryRules.PageSize);
    }

    /// <summary>The book with <c>canEdit</c> and the caller's own reading of it.</summary>
    public async Task<LibraryOutcome<BookResponse>> GetAsync(LibraryCaller caller, int id, CancellationToken token = default)
    {
        var outcome = Found(caller, await _repository.GetBookAsync(id, token));
        if (outcome.Response is not { } book) return outcome;

        var reading = await _readings.FindForBookAsync(caller.UserId, id, token);

        return LibraryOutcome<BookResponse>.Ok(book with { Reading = reading });
    }

    public async Task<LibraryOutcome<BookResponse>> GetByIsbnAsync(LibraryCaller caller, string isbn, CancellationToken token = default)
    {
        var error = Isbn.TryNormalize(isbn, out var isbn13);
        if (error != IsbnError.None) return LibraryOutcome<BookResponse>.Refused(LibraryStatus.Invalid, IsbnCode(error));

        return Found(caller, await _repository.GetBookByIsbnAsync(isbn13, token));
    }

    public async Task<LibraryOutcome<BookResponse>> CreateAsync(LibraryCaller caller, SaveBookRequest request, CancellationToken token = default)
    {
        if (!TryRead(request, out var data, out var code)) return LibraryOutcome<BookResponse>.Refused(LibraryStatus.Invalid, code);

        return Written(caller, await _repository.CreateBookAsync(caller, data!, token));
    }

    public async Task<LibraryOutcome<BookResponse>> UpdateAsync(LibraryCaller caller, int id, SaveBookRequest request, CancellationToken token = default)
    {
        if (!TryRead(request, out var data, out var code)) return LibraryOutcome<BookResponse>.Refused(LibraryStatus.Invalid, code);

        return Written(caller, await _repository.UpdateBookAsync(id, caller, data!, token));
    }

    public async Task<LibraryOutcome<BookResponse>> DeleteAsync(LibraryCaller caller, int id, CancellationToken token = default)
    {
        var write = await _repository.DeleteBookAsync(id, caller, token);

        return write.Status == LibraryWriteStatus.Ok
            ? LibraryOutcome<BookResponse>.Ok(null)
            : LibraryOutcome<BookResponse>.From(write, LibraryErrorCodes.InUse);
    }

    public async Task<LibraryOutcome<BookResponse>> MergeAsync(LibraryCaller caller, int id, int intoId, CancellationToken token = default)
    {
        if (LibraryMerge.Refusal<BookResponse>(caller, id, intoId) is { } refusal) return refusal;

        return Written(caller, await _repository.MergeBooksAsync(id, intoId, caller, token));
    }

    public Task<LibraryOutcome<MergePreviewResponse>> PreviewMergeAsync(LibraryCaller caller, int id, int intoId, CancellationToken token = default) =>
        LibraryMerge.PreviewAsync(_repository, caller, LibraryEntryKind.Book, id, intoId, token);

    private static LibraryOutcome<BookResponse> Found(LibraryCaller caller, LibraryBook? book) => book is null
        ? LibraryOutcome<BookResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound)
        : LibraryOutcome<BookResponse>.Ok(ToResponse(book, caller));

    private static LibraryOutcome<BookResponse> Written(LibraryCaller caller, LibraryWrite<LibraryBook> write) =>
        write.Status == LibraryWriteStatus.Ok
            ? LibraryOutcome<BookResponse>.Ok(ToResponse(write.Entry!, caller))
            : LibraryOutcome<BookResponse>.From(write, LibraryErrorCodes.InUse);

    private bool TryRead(SaveBookRequest request, out BookData? data, out string code)
    {
        data = null;
        code = string.Empty;

        ValidationResult result = _validator.Validate(request);
        if (!result.IsValid)
        {
            code = result.Errors[0].ErrorCode;
            return false;
        }

        var isbns = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var input in request.Isbns ?? [])
        {
            if (string.IsNullOrWhiteSpace(input)) continue;

            var error = Isbn.TryNormalize(input, out var isbn13);
            if (error != IsbnError.None)
            {
                code = IsbnCode(error);
                return false;
            }

            isbns.Add(isbn13);
        }

        data = new BookData(LibraryText.Clean(request.Title)!, LibraryText.Clean(request.Subtitle), request.AuthorIds!.ToList(), request.PublisherId,
            request.FirstPage, request.LastPage, request.Year, LibraryText.Clean(request.Edition), LibraryText.Clean(request.Description), isbns.ToList());

        return true;
    }

    private static string IsbnCode(IsbnError error) =>
        error == IsbnError.CheckDigit ? LibraryErrorCodes.IsbnCheckDigit : LibraryErrorCodes.IsbnFormat;

    private static BookResponse ToResponse(LibraryBook book, LibraryCaller caller) => new(
        book.Id,
        book.Data.Title,
        book.Data.Subtitle,
        book.Authors.Select(a => new BookAuthorResponse(a.Id, a.LastName, a.FirstName, a.Note)).ToList(),
        book.Publisher is { } p ? new BookPublisherResponse(p.Id, p.Name, p.Place) : null,
        book.Data.FirstPage,
        book.Data.LastPage,
        book.Data.Year,
        book.Data.Edition,
        book.Data.Description,
        book.Data.Isbns,
        LibraryRules.CanEdit(caller, book.CreatedByUserId));
}
