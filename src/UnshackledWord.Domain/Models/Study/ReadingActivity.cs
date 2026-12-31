namespace UnshackledWord.Domain.Models.Study;

/// <summary>Speed over the last weeks and the month in which the read-through would be finished at that speed.</summary>
public sealed record ReadingPace(double VersesPerDay, DateOnly FinishDate);

/// <summary>Streak, pace and finish date over local days (roadmap 0046, "How the numbers are counted").</summary>
public static class ReadingActivity
{
    /// <summary>Days shown on the dashboard and used for the pace, ending today.</summary>
    public const int WindowDays = 28;

    private const int MinPaceDivisor = 7;
    private const int MinActiveDays = 7;
    private const int MaxYearsAhead = 10;

    /// <summary>Active days in a row up to today. An empty today does not break the streak, an empty yesterday does.</summary>
    public static int CurrentStreak(IReadOnlySet<DateOnly> activeDays, DateOnly today)
    {
        var day = activeDays.Contains(today) ? today : today.AddDays(-1);
        var streak = 0;
        while (activeDays.Contains(day))
        {
            streak++;
            day = day.AddDays(-1);
        }

        return streak;
    }

    public static int LongestStreak(IEnumerable<DateOnly> activeDays)
    {
        var longest = 0;
        var current = 0;
        DateOnly? previous = null;
        foreach (var day in activeDays.Distinct().Order())
        {
            current = previous?.AddDays(1) == day ? current + 1 : 1;
            longest = Math.Max(longest, current);
            previous = day;
        }

        return longest;
    }

    /// <summary>
    /// Verses of the last <see cref="WindowDays"/> days divided by the days since the first counted verse (7 to 28). Null with nothing left to read,
    /// fewer than 7 active days in the window or a finish more than 10 years ahead.
    /// </summary>
    /// <param name="versesByDay">Counted verses of the active read-through per local day, whole history.</param>
    public static ReadingPace? Pace(IReadOnlyDictionary<DateOnly, int> versesByDay, int remainingVerses, DateOnly today)
    {
        if (remainingVerses <= 0)
        {
            return null;
        }

        var counted = versesByDay.Where(d => d.Value > 0 && d.Key <= today).ToList();
        var window = counted.Where(d => d.Key > today.AddDays(-WindowDays)).ToList();
        if (window.Count < MinActiveDays)
        {
            return null;
        }

        var sinceFirst = today.DayNumber - counted.Min(d => d.Key).DayNumber + 1;
        var pace = window.Sum(d => d.Value) / (double)Math.Clamp(sinceFirst, MinPaceDivisor, WindowDays);
        var daysLeft = Math.Ceiling(remainingVerses / pace);
        var limit = today.AddYears(MaxYearsAhead);

        return daysLeft > limit.DayNumber - today.DayNumber ? null : new ReadingPace(pace, today.AddDays((int)daysLeft));
    }
}
