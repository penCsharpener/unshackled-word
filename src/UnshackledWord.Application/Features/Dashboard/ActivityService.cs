using System.Globalization;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Dashboard;

namespace UnshackledWord.Application.Features.Dashboard;

public sealed class ActivityService
{
    private readonly IActivityRepository _activity;
    private readonly IReadingRepository _reading;
    private readonly TimeProvider _clock;

    public ActivityService(IActivityRepository activity, IReadingRepository reading, TimeProvider clock)
    {
        _activity = activity;
        _reading = reading;
        _clock = clock;
    }

    public async Task<ActivityResponse> GetAsync(int userId, string timeZone, CancellationToken token = default)
    {
        var (today, days) = await _activity.GetDaysAsync(userId, timeZone, _clock.GetUtcNow(), token);
        var passes = await _reading.ListPassesAsync(userId, token);

        return Build(today, days, passes.FirstOrDefault(p => p.IsActive));
    }

    public static ActivityResponse Build(DateOnly today, IReadOnlyList<ActivityDayRecord> days, ReadingPass? activePass)
    {
        var byDate = days.ToDictionary(d => d.Date);
        var active = days.Where(d => d.Verses > 0 || d.Reviews > 0).Select(d => d.Date).ToHashSet();
        var pace = activePass is null
            ? null
            : ReadingActivity.Pace(days.ToDictionary(d => d.Date, d => d.ActiveVerses), activePass.TotalVerses - activePass.ReadVerses, today);

        return new ActivityResponse
        {
            Today = today,
            Days = Enumerable.Range(0, ReadingActivity.WindowDays)
                .Select(i => today.AddDays(i - ReadingActivity.WindowDays + 1))
                .Select(date => byDate.TryGetValue(date, out var d)
                    ? new ActivityDayDto { Date = date, Verses = d.Verses, Reviews = d.Reviews }
                    : new ActivityDayDto { Date = date })
                .ToList(),
            CurrentStreak = ReadingActivity.CurrentStreak(active, today),
            LongestStreak = ReadingActivity.LongestStreak(active),
            Pace = pace is null
                ? null
                : new ActivityPaceDto
                {
                    VersesPerDay = Math.Round(pace.VersesPerDay, 1, MidpointRounding.AwayFromZero),
                    FinishMonth = pace.FinishDate.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                },
        };
    }
}
