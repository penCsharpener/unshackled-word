using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Tests.Features.Books;

/// <summary>Roadmap 0047.7: the checks of a request and the numbers of a goal.</summary>
public class StudyGoalServiceTests
{
    private static readonly DateOnly Today = new(2027, 1, 1);

    private readonly IStudyGoalRepository _repository = Substitute.For<IStudyGoalRepository>();
    private readonly IReadingRepository _readings = Substitute.For<IReadingRepository>();
    private readonly IActivityRepository _timeZones = Substitute.For<IActivityRepository>();
    private readonly StudyGoalService _service;

    public StudyGoalServiceTests()
    {
        _timeZones.TimeZoneExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var ok = new StudyGoalWrite(StudyGoalWriteStatus.Ok, Goal("open"));
        _repository.CreateAsync(default, default!, default!, default, default).ReturnsForAnyArgs(ok);
        _repository.UpdateAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(ok);
        _readings.TodayAsync(default!, default, default).ReturnsForAnyArgs(Today);
        _service = new StudyGoalService(_repository, _readings, _timeZones, TimeProvider.System);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static StoredReading Reading(int id, int pages, string state = "open", DateOnly? due = null, params StoredEntry[] entries) =>
        new(id, state, 1, pages, due, null, DateTimeOffset.UnixEpoch, new ReadingBookResponse(id, "T" + id, null, [], 1, pages), entries);

    private static StoredStudyGoal Goal(string state, params StoredReading[] readings) =>
        new(1, "Goal", Today.AddDays(29), state, DateTimeOffset.UnixEpoch, readings);

    [Theory]
    [InlineData(100, "open", 10)]
    [InlineData(100, "abandoned", 4)]
    public void The_daily_number_is_over_the_sum_without_given_up_books(int first, string secondState, int pagesPerDay)
    {
        var response = StudyGoalNumbers.Response(Goal("open", Reading(1, first), Reading(2, 200, secondState)), Today);

        response.Numbers.Due!.PagesPerDay.ShouldBe(pagesPerDay);
        response.Readings.Select(r => r.PagesTotal).ShouldBe([100, 200]);
    }

    [Fact]
    public void A_day_counts_once_over_two_books()
    {
        var entry = new StoredEntry(1, Today, 1, 10);

        var response = StudyGoalNumbers.Response(Goal("open", Reading(1, 100, entries: entry), Reading(2, 200, entries: entry)), Today);

        (response.Numbers.ReadingDays, response.Numbers.PagesRead, response.Numbers.PerReadingDay!.Pages).ShouldBe((1, 20, 20.0));
    }

    [Fact]
    public void A_later_due_date_of_an_open_reading_is_flagged()
    {
        var late = Today.AddDays(40);

        var response = StudyGoalNumbers.Response(
            Goal("open", Reading(1, 10, due: late), Reading(2, 10, "finished", late), Reading(3, 10, due: Today), Reading(4, 10)), Today);

        response.Readings.Select(r => r.DueAfterGoal).ShouldBe([true, false, false, false]);
    }

    [Theory]
    [InlineData("finished")]
    [InlineData("abandoned")]
    public void A_closed_goal_has_no_speeds_and_no_daily_number(string state)
    {
        var numbers = StudyGoalNumbers.Response(Goal(state, Reading(1, 100, entries: new StoredEntry(1, Today, 1, 10))), Today).Numbers;

        (numbers.PagesTotal, numbers.PagesRead, numbers.PerCalendarDay, numbers.PerReadingDay, numbers.NoForecast, numbers.Due)
            .ShouldBe((100, 10, null, null, null, null));
    }

    [Fact]
    public void An_empty_goal_has_zeros()
    {
        var response = StudyGoalNumbers.Response(Goal("open"), Today);

        (response.Numbers.PagesTotal, response.Numbers.PagesRead, response.Numbers.PagesRemaining, response.Readings.Count).ShouldBe((0, 0, 0, 0));
    }

    public static TheoryData<string?, bool, int[]?, string?, string?> Requests => new()
    {
        { "Goal", true, [1, 2], "Europe/Berlin", null },
        { "  " + new string('a', 120) + "  ", true, [1], "Europe/Berlin", null },
        { "   ", true, [1], "Europe/Berlin", LibraryErrorCodes.Name },
        { new string('a', 121), true, [1], "Europe/Berlin", LibraryErrorCodes.Name },
        { "Goal", false, [1], "Europe/Berlin", LibraryErrorCodes.DueDate },
        { "Goal", true, null, "Europe/Berlin", LibraryErrorCodes.Books },
        { "Goal", true, [], "Europe/Berlin", LibraryErrorCodes.Books },
        { "Goal", true, [.. Enumerable.Range(1, 51)], "Europe/Berlin", LibraryErrorCodes.Books },
        { "Goal", true, [3, 3], "Europe/Berlin", LibraryErrorCodes.DuplicateBook },
        { "Goal", true, [1], "+02:00", LibraryErrorCodes.TimeZone },
    };

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task A_new_goal_is_checked(string? name, bool due, int[]? books, string? timeZone, string? refusal)
    {
        var outcome = await _service.CreateAsync(5,
            new CreateStudyGoalRequest { Name = name, DueDate = due ? Today : null, BookIds = books?.ToList(), TimeZone = timeZone }, Ct);

        outcome.Problem?.Code.ShouldBe(refusal);
        outcome.Status.ShouldBe(refusal is null ? LibraryStatus.Ok : LibraryStatus.Invalid);
    }

    [Theory]
    [InlineData(StudyGoalWriteStatus.NotFound, LibraryStatus.NotFound, LibraryErrorCodes.NotFound)]
    [InlineData(StudyGoalWriteStatus.UnknownBook, LibraryStatus.Invalid, LibraryErrorCodes.UnknownBook)]
    [InlineData(StudyGoalWriteStatus.NoBooks, LibraryStatus.Invalid, LibraryErrorCodes.Books)]
    [InlineData(StudyGoalWriteStatus.Closed, LibraryStatus.Conflict, LibraryErrorCodes.GoalClosed)]
    public async Task A_refused_change_gets_its_code(StudyGoalWriteStatus result, LibraryStatus status, string code)
    {
        _repository.UpdateAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(new StudyGoalWrite(result));

        var outcome = await _service.UpdateAsync(5,
            new UpdateStudyGoalRequest { Id = 1, Name = "G", DueDate = Today, State = "open", BookIds = [1], TimeZone = "Europe/Berlin" }, Ct);

        (outcome.Status, outcome.Problem!.Code).ShouldBe((status, code));
    }

    [Fact]
    public async Task An_unknown_state_is_refused()
    {
        var update = await _service.UpdateAsync(5,
            new UpdateStudyGoalRequest { Id = 1, Name = "G", DueDate = Today, State = "done", BookIds = [1], TimeZone = "Europe/Berlin" }, Ct);
        var list = await _service.ListAsync(5, new ListStudyGoalsRequest { State = "done", TimeZone = "Europe/Berlin" }, Ct);

        (update.Problem!.Code, list.Problem!.Code).ShouldBe((LibraryErrorCodes.State, LibraryErrorCodes.State));
    }
}
