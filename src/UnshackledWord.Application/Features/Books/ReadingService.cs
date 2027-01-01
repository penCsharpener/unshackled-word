using FluentValidation.Results;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Readings of library books (roadmap 0047.4). Somebody else's reading is answered like one that does not exist.</summary>
public sealed class ReadingService
{
    private readonly IReadingRepository _repository;
    private readonly TimeProvider _clock;
    private readonly CreateReadingRequestValidator _createValidator;
    private readonly UpdateReadingRequestValidator _updateValidator;

    public ReadingService(IReadingRepository repository, IActivityRepository timeZones, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
        _createValidator = new CreateReadingRequestValidator(timeZones.TimeZoneExistsAsync);
        _updateValidator = new UpdateReadingRequestValidator(timeZones.TimeZoneExistsAsync);
    }

    public async Task<LibraryOutcome<ReadingListResponse>> ListAsync(int userId, string? state, CancellationToken token = default)
    {
        var filter = LibraryText.Clean(state);
        if (filter is not null && !ReadingStates.IsKnown(filter))
        {
            return LibraryOutcome<ReadingListResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.State);
        }

        return LibraryOutcome<ReadingListResponse>.Ok(new ReadingListResponse(await _repository.ListAsync(userId, filter, token)));
    }

    public async Task<LibraryOutcome<ReadingResponse>> GetAsync(int userId, int id, CancellationToken token = default) =>
        await _repository.GetAsync(userId, id, token) is { } reading
            ? LibraryOutcome<ReadingResponse>.Ok(reading)
            : LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);

    public async Task<LibraryOutcome<ReadingResponse>> CreateAsync(int userId, CreateReadingRequest request, CancellationToken token = default)
    {
        if (Refusal(await _createValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var reading = new NewReading(request.BookId, request.FromPage, request.ToPage, request.DueDate, request.State ?? ReadingStates.Open);

        return Written(await _repository.CreateAsync(userId, reading, request.TimeZone!, _clock.GetUtcNow(), token));
    }

    public async Task<LibraryOutcome<ReadingResponse>> UpdateAsync(int userId, int id, UpdateReadingRequest request,
        CancellationToken token = default)
    {
        if (Refusal(await _updateValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var change = new ReadingChange(new PageRange(request.FromPage!.Value, request.ToPage!.Value), request.DueDate, request.State!);

        return Written(await _repository.UpdateAsync(userId, id, change, request.TimeZone!, _clock.GetUtcNow(), token));
    }

    public async Task<LibraryOutcome<ReadingResponse>> DeleteAsync(int userId, int id, CancellationToken token = default) =>
        await _repository.DeleteAsync(userId, id, token)
            ? LibraryOutcome<ReadingResponse>.Ok(null)
            : LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);

    private static LibraryOutcome<ReadingResponse>? Refusal(ValidationResult result) => result.IsValid
        ? null
        : LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Invalid, result.Errors[0].ErrorCode);

    private static LibraryOutcome<ReadingResponse> Written(ReadingWrite write) => write.Status switch
    {
        ReadingWriteStatus.Ok => LibraryOutcome<ReadingResponse>.Ok(write.Reading),
        ReadingWriteStatus.NotFound => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound),
        ReadingWriteStatus.UnknownBook => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook),
        ReadingWriteStatus.OutsideBook => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.Pages),
        ReadingWriteStatus.Closed => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Conflict, LibraryErrorCodes.ReadingClosed),
        ReadingWriteStatus.OpenExists => new(LibraryStatus.Conflict, null,
            new LibraryProblem { Code = LibraryErrorCodes.OpenReadingExists, ExistingId = write.OpenId }),
        _ => throw new InvalidOperationException($"Unknown result: {write.Status}."),
    };
}
