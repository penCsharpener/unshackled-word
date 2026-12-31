using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Domain.Tests.Model;

public class ReadingActivityTests
{
    private static readonly DateOnly Today = new(2026, 3, 10);

    private static HashSet<DateOnly> DaysAgo(params int[] offsets) => [.. offsets.Select(o => Today.AddDays(-o))];

    private static Dictionary<DateOnly, int> Verses(int perDay, params int[] offsets) => offsets.ToDictionary(o => Today.AddDays(-o), _ => perDay);

    [Theory]
    [InlineData(new int[0], 0, 0)] // empty history
    [InlineData(new[] { 0 }, 1, 1)] // single day
    [InlineData(new[] { 1, 2, 3 }, 3, 3)] // empty today does not break it
    [InlineData(new[] { 2, 3 }, 0, 2)] // empty yesterday does
    [InlineData(new[] { 0, 2, 3, 4 }, 1, 3)] // gap
    public void Streaks_ShouldFollowTheRules(int[] offsets, int current, int longest)
    {
        var days = DaysAgo(offsets);

        ReadingActivity.CurrentStreak(days, Today).ShouldBe(current);
        ReadingActivity.LongestStreak(days).ShouldBe(longest);
    }

    [Fact]
    public void Pace_ShouldDivideByTheDaysSinceTheFirstVerseButAtLeastSeven()
    {
        var pace = ReadingActivity.Pace(Verses(14, 0, 1, 2, 3, 4, 5, 6), 280, Today).ShouldNotBeNull();

        pace.VersesPerDay.ShouldBe(14);
        pace.FinishDate.ShouldBe(Today.AddDays(20));
    }

    [Fact]
    public void Pace_ShouldDivideBy28ForAnOlderReadThroughAndIgnoreVersesBeforeTheWindow()
    {
        var days = Verses(28, 0, 1, 2, 3, 4, 5, 27);
        days[Today.AddDays(-6)] = 28;
        days[Today.AddDays(-28)] = 500;

        ReadingActivity.Pace(days, 800, Today).ShouldNotBeNull().VersesPerDay.ShouldBe(8);
    }

    [Fact]
    public void Pace_ShouldBeHiddenWithFewerThanSevenActiveDays() =>
        ReadingActivity.Pace(Verses(30, 0, 1, 2, 3, 4, 5), 100, Today).ShouldBeNull();

    [Fact]
    public void Pace_ShouldBeHiddenWithoutHistory() => ReadingActivity.Pace(new Dictionary<DateOnly, int>(), 100, Today).ShouldBeNull();

    [Fact]
    public void Pace_ShouldBeHiddenWithNothingRemaining() =>
        ReadingActivity.Pace(Verses(30, 0, 1, 2, 3, 4, 5, 6), 0, Today).ShouldBeNull();

    [Fact]
    public void Pace_ShouldBeHiddenMoreThanTenYearsAhead()
    {
        var days = Verses(1, 0, 1, 2, 3, 4, 5, 6); // one verse a day
        var tenYears = Today.AddYears(10).DayNumber - Today.DayNumber;

        ReadingActivity.Pace(days, tenYears, Today).ShouldNotBeNull();
        ReadingActivity.Pace(days, tenYears + 1, Today).ShouldBeNull();
    }
}
