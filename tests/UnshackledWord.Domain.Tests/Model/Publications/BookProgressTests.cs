using UnshackledWord.Domain.Models.Publications;

namespace UnshackledWord.Domain.Tests.Model.Publications;

/// <summary>Roadmap 0047.5 and 0047.6: the rules of <c>05-progress-and-forecast.md</c>.</summary>
public class BookProgressTests
{
    /// <summary>A Thursday.</summary>
    private static readonly DateOnly Today = new(2027, 1, 7);

    private static DateOnly Ago(int days) => Today.AddDays(-days);

    private static ProgressEntry E(int daysAgo, int from, int to) => new(Ago(daysAgo), from, to);

    private static ProgressEntry Before(int from, int to) => new(null, from, to);

    private static ProgressReading Open(int last, params ProgressEntry[] entries) => new(1, last, ProgressState.Open, entries);

    private static ProgressResult Of(ProgressReading reading, DateOnly? due = null) => BookProgress.Calculate(reading, due, Today);

    private static int NewOn(ProgressResult result, int daysAgo) => result.NewPagesByDay.GetValueOrDefault(Ago(daysAgo));

    private static ProgressEntry[] Example() => [E(3, 1, 20), E(1, 21, 50), E(0, 41, 60)];

    [Fact]
    public void The_worked_example()
    {
        var result = Of(Open(300, Example()), Today.AddDays(9));

        new[] { NewOn(result, 3), NewOn(result, 2), NewOn(result, 1), NewOn(result, 0) }.ShouldBe([20, 0, 30, 10]);
        (result.PagesTotal, result.PagesRead, result.PagesRemaining, result.ReadingDays).ShouldBe((300, 60, 240, 3));
        result.PerCalendarDay.ShouldBe(new ProgressSpeed(15, Today.AddDays(16)));
        result.PerReadingDay.ShouldBe(new ProgressSpeed(20, Today.AddDays(12)));
        result.NoForecast.ShouldBeNull();
        result.Due.ShouldBe(new ProgressDue(Today.AddDays(9), 25, 10, 0));
        BookProgress.NewPagesPerEntry(1, 300, Example()).ShouldBe([20, 30, 10]);
        BookProgress.NextPage(1, 300, Example()).ShouldBe(61);
    }

    [Fact]
    public void The_order_of_the_input_does_not_matter_and_before_comes_before_all_days()
    {
        ProgressEntry[] entries = [E(0, 1, 30), E(2, 11, 20), Before(15, 25), E(1, 5, 12)];

        foreach (var order in new[] { entries, entries.Reverse().ToArray() })
        {
            var result = Of(Open(100, order));

            new[] { NewOn(result, 2), NewOn(result, 1), NewOn(result, 0) }.ShouldBe([4, 6, 9]);
            (result.PagesRead, result.PagesRemaining, result.ReadingDays).ShouldBe((30, 70, 3));
        }

        BookProgress.NewPagesPerEntry(1, 100, entries).ShouldBe([9, 4, 11, 6]);
    }

    [Fact]
    public void Pages_outside_the_readers_range_are_clipped()
    {
        var result = Of(new ProgressReading(11, 20, ProgressState.Open, [E(1, 1, 13), E(0, 18, 99), E(2, 30, 40)]));

        (result.PagesTotal, result.PagesRead, result.PagesRemaining, result.ReadingDays).ShouldBe((10, 6, 4, 2));
        new[] { NewOn(result, 2), NewOn(result, 1), NewOn(result, 0) }.ShouldBe([0, 3, 3]);
    }

    [Fact]
    public void Marked_as_read_everything_is_read_and_the_days_stay_and_reopening_brings_the_record_back()
    {
        var finished = Of(Open(300, Example()) with { State = ProgressState.Finished }, Today.AddDays(9));

        (finished.PagesTotal, finished.PagesRead, finished.PagesRemaining).ShouldBe((300, 300, 0));
        finished.NewPagesByDay.OrderBy(d => d.Key).Select(d => d.Value).ShouldBe([20, 30, 10]);
        (finished.PerCalendarDay, finished.PerReadingDay, finished.NoForecast, finished.Due).ShouldBe((null, null, null, null));
        Of(Open(300, Example())).PagesRead.ShouldBe(60);
    }

    [Fact]
    public void A_given_up_book_keeps_its_read_pages_and_has_nothing_to_plan()
    {
        var result = Of(Open(300, Example()) with { State = ProgressState.Abandoned }, Today.AddDays(9));

        (result.PagesTotal, result.PagesRead, result.PagesRemaining).ShouldBe((300, 60, 0));
        (result.PerCalendarDay, result.PerReadingDay, result.NoForecast, result.Due).ShouldBe((null, null, null, null));
    }

    [Fact]
    public void The_window_is_28_days_with_today_and_27_without()
    {
        ProgressEntry[] old = [E(27, 1, 9), E(26, 10, 18), E(25, 19, 27)];

        // Without pages today the window is today-27 to yesterday.
        var without = Of(Open(1000, old));
        without.ReadingDays.ShouldBe(3);
        without.PerCalendarDay!.Pages.ShouldBe(1);

        // The day before that is outside, whether today counts or not.
        var older = Of(Open(1000, [E(28, 501, 600), .. old]));
        (older.PagesRead, older.ReadingDays).ShouldBe((127, 3));
        older.PerCalendarDay!.Pages.ShouldBe(1);

        // With pages today it starts at today-27 as well and has 28 days.
        var with = Of(Open(1000, [.. old, E(0, 28, 28)]));
        with.ReadingDays.ShouldBe(4);
        with.PerCalendarDay!.Pages.ShouldBe(1);
        with.PerReadingDay!.Pages.ShouldBe(7);
        with.PerCalendarDay.FinishOn.ShouldBe(Today.AddDays(972));
    }

    [Fact]
    public void The_window_starts_with_the_first_day_with_new_pages_and_today_counts_only_with_pages()
    {
        var yesterday = Of(Open(100, E(3, 1, 10), E(2, 11, 20), E(1, 21, 30)));
        yesterday.PerCalendarDay!.Pages.ShouldBe(10);

        // Re-reading today adds no page, so today stays outside.
        var reread = Of(Open(100, E(3, 1, 10), E(2, 11, 20), E(1, 21, 30), E(0, 1, 30)));
        reread.PerCalendarDay.ShouldBe(yesterday.PerCalendarDay);

        // "Vorher gelesen" does not start the window.
        var before = Of(Open(100, Before(50, 99), E(3, 1, 10), E(2, 11, 20), E(1, 21, 30)));
        before.PerCalendarDay!.Pages.ShouldBe(10);
        before.PagesRead.ShouldBe(80);
    }

    [Fact]
    public void A_forecast_needs_three_reading_days()
    {
        var two = Of(Open(100, E(2, 1, 10), E(1, 11, 20)));
        (two.ReadingDays, two.NoForecast).ShouldBe((2, NoForecastReason.TooFewReadingDays));
        two.PerCalendarDay.ShouldBe(new ProgressSpeed(10, null));
        two.PerReadingDay.ShouldBe(new ProgressSpeed(10, null));

        var three = Of(Open(100, E(2, 1, 10), E(1, 11, 20), E(0, 21, 30)));
        (three.ReadingDays, three.NoForecast).ShouldBe((3, null));
        three.PerReadingDay!.FinishOn.ShouldBe(Today.AddDays(7));
    }

    [Fact]
    public void An_empty_window_says_so()
    {
        foreach (var reading in new[] { Open(100), Open(100, Before(1, 10)), Open(100, E(40, 1, 10)), Open(100, E(-1, 1, 10)) })
        {
            var result = Of(reading);

            (result.ReadingDays, result.NoForecast).ShouldBe((0, NoForecastReason.NoRecentReading));
            (result.PerCalendarDay, result.PerReadingDay).ShouldBe((null, null));
        }
    }

    [Fact]
    public void A_day_after_today_counts_as_read_but_not_for_the_speed()
    {
        var result = Of(Open(100, [.. Example(), E(-1, 61, 70)]), Today.AddDays(9));

        (result.PagesRead, result.PagesRemaining, result.ReadingDays).ShouldBe((70, 30, 3));
        result.PerCalendarDay!.Pages.ShouldBe(15);
        result.Due.ShouldBe(new ProgressDue(Today.AddDays(9), 4, 10, 0));
    }

    [Fact]
    public void Ten_years_ahead_is_still_a_forecast_and_a_day_more_is_none()
    {
        ProgressEntry[] one = [E(3, 1, 1), E(2, 2, 2), E(1, 3, 3)];
        var tenYears = Today.AddYears(10).DayNumber - Today.DayNumber;

        var last = Of(Open(3 + tenYears, one));
        (last.PerReadingDay!.FinishOn, last.NoForecast).ShouldBe((Today.AddYears(10), null));

        var over = Of(Open(4 + tenYears, one));
        (over.PerCalendarDay!.FinishOn, over.PerReadingDay!.FinishOn, over.NoForecast).ShouldBe((null, null, NoForecastReason.TooFarAhead));
    }

    [Fact]
    public void Only_the_slower_speed_can_be_too_far_ahead()
    {
        var result = Of(Open(1003, E(27, 1, 1), E(26, 2, 2), E(25, 3, 3)));

        result.PerCalendarDay!.FinishOn.ShouldBeNull();
        result.PerReadingDay!.FinishOn.ShouldBe(Today.AddDays(1000));
        result.NoForecast.ShouldBe(NoForecastReason.TooFarAhead);
    }

    [Fact]
    public void Due_today_asks_for_everything_unread_this_morning()
    {
        Of(Open(300, Example()), Today).Due.ShouldBe(new ProgressDue(Today, 250, 10, 0));
    }

    [Fact]
    public void A_daily_number_is_rounded_up()
    {
        Of(Open(300, Example()), Today.AddDays(2)).Due!.PagesPerDay.ShouldBe(84);
    }

    [Fact]
    public void A_passed_due_date_counts_the_days_and_has_no_daily_number()
    {
        var result = Of(Open(300, Example()), Ago(3));

        result.Due.ShouldBe(new ProgressDue(Ago(3), null, 10, 3));
        result.PagesRemaining.ShouldBe(240);
    }

    /// <summary>All read but not marked as read: nothing remains, there is no forecast and nothing is missing or overdue.</summary>
    [Fact]
    public void Everything_read_in_an_open_reading_needs_no_forecast()
    {
        ProgressReading reading = Open(30, E(2, 1, 10), E(1, 11, 20), E(0, 21, 30));

        var result = Of(reading, Today.AddDays(4));

        (result.PagesRead, result.PagesRemaining, result.NoForecast).ShouldBe((30, 0, null));
        result.PerCalendarDay.ShouldBe(new ProgressSpeed(10, null));
        result.PerReadingDay.ShouldBe(new ProgressSpeed(10, null));
        result.Due.ShouldBe(new ProgressDue(Today.AddDays(4), 2, 10, 0));
        Of(reading, Ago(2)).Due.ShouldBe(new ProgressDue(Ago(2), null, 10, 0));
        BookProgress.NextPage(1, 30, reading.Entries).ShouldBeNull();

        var before = Of(Open(30, Before(1, 30)), Today.AddDays(4));
        (before.PerCalendarDay, before.NoForecast, before.Due!.PagesPerDay).ShouldBe((null, null, 0));
    }

    [Theory]
    [InlineData(new[] { 1, 20 }, 21)]
    // After the last recorded entry, not after the furthest page.
    [InlineData(new[] { 80, 90, 1, 20 }, 21)]
    // The first unread page after it, over what is read already.
    [InlineData(new[] { 21, 40, 1, 20 }, 41)]
    // Nothing unread after it: the first unread page.
    [InlineData(new[] { 91, 100 }, 1)]
    [InlineData(new int[0], 1)]
    [InlineData(new[] { 1, 100 }, null)]
    public void The_next_page(int[] spans, int? expected)
    {
        var entries = spans.Chunk(2).Select(s => Before(s[0], s[1])).ToList();

        BookProgress.NextPage(1, 100, entries).ShouldBe(expected);
    }

    [Fact]
    public void A_sum_of_two_readings_counts_a_day_once_and_the_same_page_number_per_book()
    {
        var first = Open(300, Example());
        var second = new ProgressReading(1, 100, ProgressState.Open, [E(3, 1, 10), E(2, 11, 20)]);

        var result = BookProgress.Sum([first, second], Today.AddDays(9), Today);

        new[] { NewOn(result, 3), NewOn(result, 2), NewOn(result, 1), NewOn(result, 0) }.ShouldBe([30, 10, 30, 10]);
        (result.PagesTotal, result.PagesRead, result.PagesRemaining, result.ReadingDays).ShouldBe((400, 80, 320, 4));
        result.PerCalendarDay.ShouldBe(new ProgressSpeed(20, Today.AddDays(16)));
        result.PerReadingDay.ShouldBe(new ProgressSpeed(20, Today.AddDays(16)));
        result.Due.ShouldBe(new ProgressDue(Today.AddDays(9), 33, 10, 0));
    }

    [Fact]
    public void A_sum_leaves_out_given_up_books_and_takes_finished_ones_whole()
    {
        var finished = new ProgressReading(1, 50, ProgressState.Finished, [E(1, 1, 5)]);
        var abandoned = Open(500, E(2, 1, 100)) with { State = ProgressState.Abandoned };

        var result = BookProgress.Sum([Open(300, Example()), finished, abandoned], null, Today);

        (result.PagesTotal, result.PagesRead, result.PagesRemaining).ShouldBe((350, 110, 240));
        new[] { NewOn(result, 2), NewOn(result, 1) }.ShouldBe([0, 35]);
    }

    /// <summary>The intervals against a page-by-page count.</summary>
    [Fact]
    public void A_finish_beyond_the_last_possible_date_is_too_far_ahead()
    {
        var shelf = Enumerable.Range(0, 400).Select(_ => Open(10_000)).Append(Open(10, E(27, 1, 1), E(1, 2, 2), E(0, 3, 3))).ToList();

        var result = BookProgress.Sum(shelf, null, Today);

        (result.PerCalendarDay!.FinishOn, result.PerReadingDay!.FinishOn, result.NoForecast).ShouldBe((null, null, NoForecastReason.TooFarAhead));
    }

    [Fact]
    public void Intervals_agree_with_counting_page_by_page()
    {
        var random = new Random(47);
        for (var run = 0; run < 3000; run++)
        {
            var from = random.Next(1, 20);
            var to = from + random.Next(0, 80);
            var entries = Enumerable.Range(0, random.Next(0, 15)).Select(_ =>
            {
                var start = random.Next(1, 110);
                var day = random.Next(-2, 8);

                return new ProgressEntry(day < -1 ? null : Ago(day), start, start + random.Next(0, random.Next(1, 40)));
            }).ToList();

            var seen = new HashSet<int>();
            var added = new int[entries.Count];
            var days = new Dictionary<DateOnly, int>();
            foreach (var (entry, index) in entries.Select((e, i) => (e, i)).OrderBy(x => x.e.ReadOn ?? DateOnly.MinValue).ThenBy(x => x.i))
            {
                for (var page = entry.FromPage; page <= entry.ToPage; page++)
                {
                    if (page < from || page > to || !seen.Add(page)) continue;
                    added[index]++;
                    if (entry.ReadOn is { } day && day <= Today) days[day] = days.GetValueOrDefault(day) + 1;
                }
            }

            var unread = Enumerable.Range(from, to - from + 1).Where(p => !seen.Contains(p)).ToList();
            int? next = unread.Count == 0 ? null
                : entries.Count > 0 && unread.Any(p => p > entries[^1].ToPage) ? unread.First(p => p > entries[^1].ToPage)
                : unread[0];

            var result = Of(new ProgressReading(from, to, ProgressState.Open, entries));

            BookProgress.NewPagesPerEntry(from, to, entries).ShouldBe(added, $"run {run}");
            (result.PagesRead, result.PagesRemaining).ShouldBe((seen.Count, unread.Count), $"run {run}");
            result.NewPagesByDay.OrderBy(d => d.Key).ShouldBe(days.OrderBy(d => d.Key), $"run {run}");
            BookProgress.NextPage(from, to, entries).ShouldBe(next, $"run {run}");
        }
    }
}
