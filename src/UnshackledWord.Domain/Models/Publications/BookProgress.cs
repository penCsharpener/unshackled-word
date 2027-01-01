namespace UnshackledWord.Domain.Models.Publications;

public enum ProgressState
{
    Open,

    /// <summary>Marked as read.</summary>
    Finished,

    /// <summary>Given up.</summary>
    Abandoned,
}

/// <summary>Pages read on a day; a null day means "vorher gelesen".</summary>
public sealed record ProgressEntry(DateOnly? ReadOn, int FromPage, int ToPage);

/// <summary>One reading: the reader's page range, its state and what was recorded.</summary>
public sealed record ProgressReading(int FromPage, int ToPage, ProgressState State, IReadOnlyList<ProgressEntry> Entries);

/// <param name="Pages">New pages per day.</param>
/// <param name="FinishOn">Null if there is no forecast.</param>
public sealed record ProgressSpeed(double Pages, DateOnly? FinishOn);

/// <param name="PagesPerDay">Null once the due date has passed.</param>
/// <param name="Today">The new pages of today.</param>
public sealed record ProgressDue(DateOnly On, int? PagesPerDay, int Today, int OverdueDays);

public enum NoForecastReason
{
    TooFewReadingDays,

    /// <summary>The window has no day with new pages.</summary>
    NoRecentReading,

    /// <summary>A speed's forecast lies more than ten years ahead.</summary>
    TooFarAhead,
}

/// <param name="NewPagesByDay">Days up to today with new pages.</param>
/// <param name="ReadingDays">Days with new pages in the window.</param>
public sealed record ProgressResult(
    int PagesTotal,
    int PagesRead,
    int PagesRemaining,
    IReadOnlyDictionary<DateOnly, int> NewPagesByDay,
    int ReadingDays,
    ProgressSpeed? PerCalendarDay,
    ProgressSpeed? PerReadingDay,
    NoForecastReason? NoForecast,
    ProgressDue? Due);

/// <summary>
/// Pages, speed, forecast and daily target of one reading or the sum of several (roadmap 0047, <c>05-progress-and-forecast.md</c>). A page counts on the
/// first day that covers it, "vorher gelesen" comes before all days.
/// </summary>
public static class BookProgress
{
    public const int WindowDays = 28;
    public const int MinReadingDays = 3;
    public const int MaxForecastYears = 10;

    public static ProgressResult Calculate(ProgressReading reading, DateOnly? due, DateOnly today) => Total([reading], due, today);

    /// <summary>The sum over several readings (a study goal): given-up ones leave it, a day counts once.</summary>
    public static ProgressResult Sum(IReadOnlyList<ProgressReading> readings, DateOnly? due, DateOnly today) =>
        Total(readings.Where(reading => reading.State != ProgressState.Abandoned).ToList(), due, today);

    /// <summary>
    /// For every entry, in the order given, the pages of the range it is the first to cover. Earlier days go first; entries of one day in the order given.
    /// </summary>
    public static int[] NewPagesPerEntry(int fromPage, int toPage, IReadOnlyList<ProgressEntry> entries)
    {
        var covered = new PageIntervals();
        var added = new int[entries.Count];
        // OrderBy is stable, and null sorts before every day.
        foreach (var index in Enumerable.Range(0, entries.Count).OrderBy(i => entries[i].ReadOn))
        {
            added[index] = covered.Add(Math.Max(fromPage, entries[index].FromPage), Math.Min(toPage, entries[index].ToPage));
        }

        return added;
    }

    /// <summary>
    /// The first unread page after the end of the last recorded entry, otherwise the first unread page; null if every page is read.
    /// <paramref name="entries"/> are in the order they were recorded.
    /// </summary>
    public static int? NextPage(int fromPage, int toPage, IReadOnlyList<ProgressEntry> entries)
    {
        var covered = new PageIntervals();
        foreach (var entry in entries) covered.Add(Math.Max(fromPage, entry.FromPage), Math.Min(toPage, entry.ToPage));

        if (entries.Count > 0 && covered.FirstGap(Math.Max(fromPage, entries[^1].ToPage + 1)) is var after && after <= toPage) return after;

        return covered.FirstGap(fromPage) is var first && first <= toPage ? first : null;
    }

    private static ProgressResult Total(IReadOnlyList<ProgressReading> readings, DateOnly? due, DateOnly today)
    {
        int total = 0, read = 0, remaining = 0;
        var days = new Dictionary<DateOnly, int>();

        foreach (var reading in readings)
        {
            var pages = reading.ToPage - reading.FromPage + 1;
            var added = NewPagesPerEntry(reading.FromPage, reading.ToPage, reading.Entries);
            var covered = added.Sum();

            total += pages;
            read += reading.State == ProgressState.Finished ? pages : covered;
            if (reading.State == ProgressState.Open) remaining += pages - covered;

            for (var i = 0; i < added.Length; i++)
            {
                // A day after today (the reader changed the time zone) counts as read, not for the speed.
                if (added[i] > 0 && reading.Entries[i].ReadOn is { } day && day <= today) days[day] = days.GetValueOrDefault(day) + added[i];
            }
        }

        var (windowDays, readingDays, windowPages) = Window(days, today);
        if (readings.All(reading => reading.State != ProgressState.Open))
        {
            return new ProgressResult(total, read, remaining, days, readingDays, null, null, null, null);
        }

        ProgressSpeed? perCalendarDay = null, perReadingDay = null;
        NoForecastReason? reason = null;
        if (readingDays > 0)
        {
            var enough = readingDays >= MinReadingDays;
            perCalendarDay = Speed(windowPages, windowDays, enough ? remaining : 0, today);
            perReadingDay = Speed(windowPages, readingDays, enough ? remaining : 0, today);
            if (remaining > 0)
            {
                reason = !enough ? NoForecastReason.TooFewReadingDays
                    : perCalendarDay.FinishOn is null || perReadingDay.FinishOn is null ? NoForecastReason.TooFarAhead
                    : null;
            }
        }
        else if (remaining > 0)
        {
            reason = NoForecastReason.NoRecentReading;
        }

        return new ProgressResult(total, read, remaining, days, readingDays, perCalendarDay, perReadingDay, reason,
            due is { } on ? Due(on, remaining, days.GetValueOrDefault(today), today) : null);
    }

    /// <summary>
    /// The last 28 days including today, not before the first day with new pages; today belongs to it only once it has new pages.
    /// </summary>
    private static (int Days, int ReadingDays, int Pages) Window(Dictionary<DateOnly, int> days, DateOnly today)
    {
        if (days.Count == 0) return default;

        var first = days.Keys.Min();
        var start = today.AddDays(1 - WindowDays);
        if (first > start) start = first;
        var end = days.ContainsKey(today) ? today : today.AddDays(-1);

        var inside = days.Where(day => day.Key >= start && day.Key <= end).ToList();

        return inside.Count == 0 ? default : (end.DayNumber - start.DayNumber + 1, inside.Count, inside.Sum(day => day.Value));
    }

    /// <summary>No forecast date for <paramref name="remaining"/> 0 or more than ten years ahead.</summary>
    private static ProgressSpeed Speed(int pages, int days, int remaining, DateOnly today)
    {
        DateOnly? finishOn = null;
        if (remaining > 0)
        {
            // Whole numbers, so that 240 pages at 60 in 4 days are exactly 16 days.
            var daysLeft = ((long)remaining * days + pages - 1) / pages;
            // Compared as a number: many books at a slow pace can lie beyond the last possible date.
            if (daysLeft <= today.AddYears(MaxForecastYears).DayNumber - today.DayNumber) finishOn = today.AddDays((int)daysLeft);
        }

        return new ProgressSpeed(Math.Round((double)pages / days, 1), finishOn);
    }

    private static ProgressDue Due(DateOnly on, int remaining, int newToday, DateOnly today)
    {
        if (on < today) return new ProgressDue(on, null, newToday, remaining > 0 ? today.DayNumber - on.DayNumber : 0);

        var days = on.DayNumber - today.DayNumber + 1;

        return new ProgressDue(on, (remaining + newToday + days - 1) / days, newToday, 0);
    }

    /// <summary>Covered pages as sorted intervals that neither overlap nor adjoin.</summary>
    private sealed class PageIntervals
    {
        private readonly List<(int From, int To)> _spans = [];

        /// <summary>Returns the number of pages that were not covered before; an empty span (from after to) adds none.</summary>
        public int Add(int from, int to)
        {
            if (from > to) return 0;

            var start = 0;
            while (start < _spans.Count && _spans[start].To < from - 1) start++;

            var end = start;
            var known = 0;
            var (mergedFrom, mergedTo) = (from, to);
            while (end < _spans.Count && _spans[end].From <= to + 1)
            {
                known += _spans[end].To - _spans[end].From + 1;
                mergedFrom = Math.Min(mergedFrom, _spans[end].From);
                mergedTo = Math.Max(mergedTo, _spans[end].To);
                end++;
            }

            _spans.RemoveRange(start, end - start);
            _spans.Insert(start, (mergedFrom, mergedTo));

            return mergedTo - mergedFrom + 1 - known;
        }

        /// <summary>The first page from <paramref name="page"/> on that is not covered.</summary>
        public int FirstGap(int page)
        {
            foreach (var (from, to) in _spans)
            {
                if (from <= page && page <= to) return to + 1;
            }

            return page;
        }
    }
}
