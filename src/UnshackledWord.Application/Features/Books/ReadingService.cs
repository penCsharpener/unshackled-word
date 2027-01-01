using FluentValidation.Results;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Readings of library books and the pages read in them (roadmap 0047.4 to 0047.6). Somebody else's reading is answered like one that does not exist.</summary>
public sealed class ReadingService
{
    private readonly IReadingRepository _repository;
    private readonly TimeProvider _clock;
    private readonly CreateReadingRequestValidator _createValidator;
    private readonly UpdateReadingRequestValidator _updateValidator;

    private readonly ListReadingsRequestValidator _listValidator;
    private readonly GetReadingRequestValidator _getValidator;
    private readonly ReadingEntryRequestValidator _entryValidator;
    private readonly DeleteReadingEntryRequestValidator _deleteEntryValidator;

    public ReadingService(IReadingRepository repository, IActivityRepository timeZones, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
        _createValidator = new CreateReadingRequestValidator(timeZones.TimeZoneExistsAsync);
        _updateValidator = new UpdateReadingRequestValidator(timeZones.TimeZoneExistsAsync);
        _listValidator = new ListReadingsRequestValidator(timeZones.TimeZoneExistsAsync);
        _getValidator = new GetReadingRequestValidator(timeZones.TimeZoneExistsAsync);
        _entryValidator = new ReadingEntryRequestValidator(timeZones.TimeZoneExistsAsync);
        _deleteEntryValidator = new DeleteReadingEntryRequestValidator(timeZones.TimeZoneExistsAsync);
    }

    public async Task<LibraryOutcome<ReadingListResponse>> ListAsync(int userId, ListReadingsRequest request, CancellationToken token = default)
    {
        var validation = await _listValidator.ValidateAsync(request, token);
        if (!validation.IsValid)
        {
            return LibraryOutcome<ReadingListResponse>.Refused(LibraryStatus.Invalid, validation.Errors[0].ErrorCode);
        }

        var today = await _repository.TodayAsync(request.TimeZone!, _clock.GetUtcNow(), token);
        var readings = await _repository.ListAsync(userId, LibraryText.Clean(request.State), token);

        return LibraryOutcome<ReadingListResponse>.Ok(
            new ReadingListResponse(readings.Select(r => ReadingNumbers.Response(r, today, detail: false)).ToList()));
    }

    public async Task<LibraryOutcome<ReadingResponse>> GetAsync(int userId, GetReadingRequest request, CancellationToken token = default)
    {
        if (Refusal(await _getValidator.ValidateAsync(request, token)) is { } refused) return refused;
        if (await _repository.GetAsync(userId, request.Id, token) is not { } reading)
        {
            return LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);
        }

        var today = await _repository.TodayAsync(request.TimeZone!, _clock.GetUtcNow(), token);

        return LibraryOutcome<ReadingResponse>.Ok(ReadingNumbers.Response(reading, today, detail: true));
    }

    public async Task<LibraryOutcome<ReadingResponse>> CreateAsync(int userId, CreateReadingRequest request, CancellationToken token = default)
    {
        if (Refusal(await _createValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var reading = new NewReading(request.BookId, request.FromPage, request.ToPage, request.DueDate, request.State ?? ReadingStates.Open);
        var now = _clock.GetUtcNow();

        return await WrittenAsync(await _repository.CreateAsync(userId, reading, request.TimeZone!, now, token), request.TimeZone!, now, token);
    }

    public async Task<LibraryOutcome<ReadingResponse>> UpdateAsync(int userId, int id, UpdateReadingRequest request,
        CancellationToken token = default)
    {
        if (Refusal(await _updateValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var change = new ReadingChange(new PageRange(request.FromPage!.Value, request.ToPage!.Value), request.DueDate, request.State!);
        var now = _clock.GetUtcNow();

        return await WrittenAsync(await _repository.UpdateAsync(userId, id, change, request.TimeZone!, now, token), request.TimeZone!, now, token);
    }

    public async Task<LibraryOutcome<ReadingResponse>> AddEntryAsync(int userId, ReadingEntryRequest request, CancellationToken token = default)
    {
        if (Refusal(await _entryValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var now = _clock.GetUtcNow();
        var write = await _repository.AddEntryAsync(userId, request.Id, Data(request), request.TimeZone!, now, token);

        return await WrittenAsync(write, request.TimeZone!, now, token);
    }

    public async Task<LibraryOutcome<ReadingResponse>> UpdateEntryAsync(int userId, ReadingEntryRequest request, CancellationToken token = default)
    {
        if (Refusal(await _entryValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var now = _clock.GetUtcNow();
        var write = await _repository.UpdateEntryAsync(userId, request.Id, request.EntryId, Data(request), request.TimeZone!, now, token);

        return await WrittenAsync(write, request.TimeZone!, now, token);
    }

    public async Task<LibraryOutcome<ReadingResponse>> DeleteEntryAsync(int userId, DeleteReadingEntryRequest request,
        CancellationToken token = default)
    {
        if (Refusal(await _deleteEntryValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var write = await _repository.DeleteEntryAsync(userId, request.Id, request.EntryId, token);

        return await WrittenAsync(write, request.TimeZone!, _clock.GetUtcNow(), token);
    }

    public async Task<LibraryOutcome<ReadingResponse>> DeleteAsync(int userId, int id, CancellationToken token = default) =>
        await _repository.DeleteAsync(userId, id, token)
            ? LibraryOutcome<ReadingResponse>.Ok(null)
            : LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);

    private static LibraryOutcome<ReadingResponse>? Refusal(ValidationResult result) => result.IsValid
        ? null
        : LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Invalid, result.Errors[0].ErrorCode);

    private static ReadingEntryData Data(ReadingEntryRequest request) =>
        new(request.ReadOn, new PageRange(request.FromPage!.Value, request.ToPage!.Value));

    private async Task<LibraryOutcome<ReadingResponse>> WrittenAsync(ReadingWrite write, string timeZone, DateTimeOffset now,
        CancellationToken token) => write.Status switch
    {
        ReadingWriteStatus.Ok => LibraryOutcome<ReadingResponse>.Ok(
            ReadingNumbers.Response(write.Reading!, await _repository.TodayAsync(timeZone, now, token), detail: true)),
        ReadingWriteStatus.NotFound => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound),
        ReadingWriteStatus.UnknownBook => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook),
        ReadingWriteStatus.OutsideBook => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.Pages),
        ReadingWriteStatus.FutureDate => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.ReadOn),
        ReadingWriteStatus.Closed => LibraryOutcome<ReadingResponse>.Refused(LibraryStatus.Conflict, LibraryErrorCodes.ReadingClosed),
        ReadingWriteStatus.OpenExists => new(LibraryStatus.Conflict, null,
            new LibraryProblem { Code = LibraryErrorCodes.OpenReadingExists, ExistingId = write.OpenId }),
        _ => throw new InvalidOperationException($"Unknown result: {write.Status}."),
    };
}
