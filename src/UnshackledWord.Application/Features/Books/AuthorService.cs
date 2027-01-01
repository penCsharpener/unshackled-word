using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Authors of the shared library (roadmap 0047.2).</summary>
public sealed class AuthorService
{
    private static readonly SaveAuthorRequestValidator Validator = new();

    private readonly ILibraryRepository _repository;

    public AuthorService(ILibraryRepository repository)
    {
        _repository = repository;
    }

    public async Task<AuthorListResponse> ListAsync(LibraryCaller caller, string? query, CancellationToken token = default)
    {
        var authors = await _repository.ListAuthorsAsync(LibraryText.Clean(query), token);

        return new AuthorListResponse(authors.Select(a => ToResponse(a, caller)).ToList());
    }

    public async Task<LibraryOutcome<AuthorResponse>> CreateAsync(LibraryCaller caller, SaveAuthorRequest request, CancellationToken token = default)
    {
        if (Refusal(request) is { } refusal) return refusal;

        return Written(caller, await _repository.CreateAuthorAsync(caller, Data(request), token));
    }

    public async Task<LibraryOutcome<AuthorResponse>> UpdateAsync(LibraryCaller caller, int id, SaveAuthorRequest request,
        CancellationToken token = default)
    {
        if (Refusal(request) is { } refusal) return refusal;

        return Written(caller, await _repository.UpdateAuthorAsync(id, caller, Data(request), token));
    }

    public async Task<LibraryOutcome<AuthorResponse>> DeleteAsync(LibraryCaller caller, int id, CancellationToken token = default)
    {
        var write = await _repository.DeleteAuthorAsync(id, caller, token);

        return write.Status == LibraryWriteStatus.Ok
            ? LibraryOutcome<AuthorResponse>.Ok(null)
            : LibraryOutcome<AuthorResponse>.From(write, LibraryErrorCodes.AuthorExists);
    }

    private static LibraryOutcome<AuthorResponse>? Refusal(SaveAuthorRequest request)
    {
        var result = Validator.Validate(request);

        return result.IsValid ? null : LibraryOutcome<AuthorResponse>.Refused(LibraryStatus.Invalid, result.Errors[0].ErrorCode);
    }

    private static AuthorData Data(SaveAuthorRequest request) =>
        new(LibraryText.Clean(request.LastName)!, LibraryText.Clean(request.FirstName), LibraryText.Clean(request.Note));

    private static LibraryOutcome<AuthorResponse> Written(LibraryCaller caller, LibraryWrite<LibraryAuthor> write) =>
        write.Status == LibraryWriteStatus.Ok
            ? LibraryOutcome<AuthorResponse>.Ok(ToResponse(write.Entry!, caller))
            : LibraryOutcome<AuthorResponse>.From(write, LibraryErrorCodes.AuthorExists);

    private static AuthorResponse ToResponse(LibraryAuthor author, LibraryCaller caller) => new(author.Id, author.Data.LastName,
        author.Data.FirstName, author.Data.Note, author.BookCount, LibraryRules.CanEdit(caller, author.CreatedByUserId));
}
