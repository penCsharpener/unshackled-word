using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Publishers of the shared library (roadmap 0047.2).</summary>
public sealed class PublisherService
{
    private static readonly SavePublisherRequestValidator Validator = new();

    private readonly ILibraryRepository _repository;

    public PublisherService(ILibraryRepository repository)
    {
        _repository = repository;
    }

    public async Task<PublisherListResponse> ListAsync(LibraryCaller caller, string? query, CancellationToken token = default)
    {
        var publishers = await _repository.ListPublishersAsync(LibraryText.Clean(query), token);

        return new PublisherListResponse(publishers.Select(a => ToResponse(a, caller)).ToList());
    }

    public async Task<LibraryOutcome<PublisherResponse>> CreateAsync(LibraryCaller caller, SavePublisherRequest request, CancellationToken token = default)
    {
        if (Refusal(request) is { } refusal) return refusal;

        return Written(caller, await _repository.CreatePublisherAsync(caller, Data(request), token));
    }

    public async Task<LibraryOutcome<PublisherResponse>> UpdateAsync(LibraryCaller caller, int id, SavePublisherRequest request,
        CancellationToken token = default)
    {
        if (Refusal(request) is { } refusal) return refusal;

        return Written(caller, await _repository.UpdatePublisherAsync(id, caller, Data(request), token));
    }

    public async Task<LibraryOutcome<PublisherResponse>> DeleteAsync(LibraryCaller caller, int id, CancellationToken token = default)
    {
        var write = await _repository.DeletePublisherAsync(id, caller, token);

        return write.Status == LibraryWriteStatus.Ok
            ? LibraryOutcome<PublisherResponse>.Ok(null)
            : LibraryOutcome<PublisherResponse>.From(write, LibraryErrorCodes.PublisherExists);
    }

    private static LibraryOutcome<PublisherResponse>? Refusal(SavePublisherRequest request)
    {
        var result = Validator.Validate(request);

        return result.IsValid ? null : LibraryOutcome<PublisherResponse>.Refused(LibraryStatus.Invalid, result.Errors[0].ErrorCode);
    }

    private static PublisherData Data(SavePublisherRequest request) =>
        new(LibraryText.Clean(request.Name)!, LibraryText.Clean(request.Place));

    private static LibraryOutcome<PublisherResponse> Written(LibraryCaller caller, LibraryWrite<LibraryPublisher> write) =>
        write.Status == LibraryWriteStatus.Ok
            ? LibraryOutcome<PublisherResponse>.Ok(ToResponse(write.Entry!, caller))
            : LibraryOutcome<PublisherResponse>.From(write, LibraryErrorCodes.PublisherExists);

    private static PublisherResponse ToResponse(LibraryPublisher publisher, LibraryCaller caller) => new(publisher.Id, publisher.Data.Name,
        publisher.Data.Place, publisher.BookCount, LibraryRules.CanEdit(caller, publisher.CreatedByUserId));
}
