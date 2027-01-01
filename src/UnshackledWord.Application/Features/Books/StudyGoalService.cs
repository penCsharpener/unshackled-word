using FluentValidation.Results;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Study goals: several readings with one due date (roadmap 0047.7). Somebody else's goal is answered like one that does not exist.</summary>
public sealed class StudyGoalService
{
    private readonly IStudyGoalRepository _repository;
    private readonly IReadingRepository _readings;
    private readonly TimeProvider _clock;
    private readonly CreateStudyGoalRequestValidator _createValidator;
    private readonly UpdateStudyGoalRequestValidator _updateValidator;
    private readonly ListStudyGoalsRequestValidator _listValidator;
    private readonly GetStudyGoalRequestValidator _getValidator;

    public StudyGoalService(IStudyGoalRepository repository, IReadingRepository readings, IActivityRepository timeZones, TimeProvider clock)
    {
        _repository = repository;
        _readings = readings;
        _clock = clock;
        _createValidator = new CreateStudyGoalRequestValidator(timeZones.TimeZoneExistsAsync);
        _updateValidator = new UpdateStudyGoalRequestValidator(timeZones.TimeZoneExistsAsync);
        _listValidator = new ListStudyGoalsRequestValidator(timeZones.TimeZoneExistsAsync);
        _getValidator = new GetStudyGoalRequestValidator(timeZones.TimeZoneExistsAsync);
    }

    public async Task<LibraryOutcome<StudyGoalListResponse>> ListAsync(int userId, ListStudyGoalsRequest request, CancellationToken token = default)
    {
        var validation = await _listValidator.ValidateAsync(request, token);
        if (!validation.IsValid)
        {
            return LibraryOutcome<StudyGoalListResponse>.Refused(LibraryStatus.Invalid, validation.Errors[0].ErrorCode);
        }

        var today = await _readings.TodayAsync(request.TimeZone!, _clock.GetUtcNow(), token);
        var goals = await _repository.ListAsync(userId, LibraryText.Clean(request.State), token);

        return LibraryOutcome<StudyGoalListResponse>.Ok(new StudyGoalListResponse(goals.Select(g => StudyGoalNumbers.Response(g, today)).ToList()));
    }

    public async Task<LibraryOutcome<StudyGoalResponse>> GetAsync(int userId, GetStudyGoalRequest request, CancellationToken token = default)
    {
        if (Refusal(await _getValidator.ValidateAsync(request, token)) is { } refused) return refused;
        if (await _repository.GetAsync(userId, request.Id, token) is not { } goal) return NotFound();

        var today = await _readings.TodayAsync(request.TimeZone!, _clock.GetUtcNow(), token);

        return LibraryOutcome<StudyGoalResponse>.Ok(StudyGoalNumbers.Response(goal, today));
    }

    public async Task<LibraryOutcome<StudyGoalResponse>> CreateAsync(int userId, CreateStudyGoalRequest request, CancellationToken token = default)
    {
        if (Refusal(await _createValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var goal = new StudyGoalData(LibraryText.Clean(request.Name)!, request.DueDate!.Value, ReadingStates.Open, request.BookIds!);
        var now = _clock.GetUtcNow();

        return await WrittenAsync(await _repository.CreateAsync(userId, goal, request.TimeZone!, now, token), request.TimeZone!, now, token);
    }

    public async Task<LibraryOutcome<StudyGoalResponse>> UpdateAsync(int userId, UpdateStudyGoalRequest request, CancellationToken token = default)
    {
        if (Refusal(await _updateValidator.ValidateAsync(request, token)) is { } refused) return refused;

        var goal = new StudyGoalData(LibraryText.Clean(request.Name)!, request.DueDate!.Value, request.State!, request.BookIds!);
        var now = _clock.GetUtcNow();
        var write = await _repository.UpdateAsync(userId, request.Id, goal, request.TimeZone!, now, token);

        return await WrittenAsync(write, request.TimeZone!, now, token);
    }

    public async Task<LibraryOutcome<StudyGoalResponse>> DeleteAsync(int userId, int id, CancellationToken token = default) =>
        await _repository.DeleteAsync(userId, id, token) ? LibraryOutcome<StudyGoalResponse>.Ok(null) : NotFound();

    private static LibraryOutcome<StudyGoalResponse> NotFound() =>
        LibraryOutcome<StudyGoalResponse>.Refused(LibraryStatus.NotFound, LibraryErrorCodes.NotFound);

    private static LibraryOutcome<StudyGoalResponse>? Refusal(ValidationResult result) => result.IsValid
        ? null
        : LibraryOutcome<StudyGoalResponse>.Refused(LibraryStatus.Invalid, result.Errors[0].ErrorCode);

    private async Task<LibraryOutcome<StudyGoalResponse>> WrittenAsync(StudyGoalWrite write, string timeZone, DateTimeOffset now,
        CancellationToken token) => write.Status switch
    {
        StudyGoalWriteStatus.Ok => LibraryOutcome<StudyGoalResponse>.Ok(
            StudyGoalNumbers.Response(write.Goal!, await _readings.TodayAsync(timeZone, now, token))),
        StudyGoalWriteStatus.NotFound => NotFound(),
        StudyGoalWriteStatus.UnknownBook => LibraryOutcome<StudyGoalResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook),
        StudyGoalWriteStatus.NoBooks => LibraryOutcome<StudyGoalResponse>.Refused(LibraryStatus.Invalid, LibraryErrorCodes.Books),
        StudyGoalWriteStatus.Closed => LibraryOutcome<StudyGoalResponse>.Refused(LibraryStatus.Conflict, LibraryErrorCodes.GoalClosed),
        _ => throw new InvalidOperationException($"Unknown result: {write.Status}."),
    };
}
