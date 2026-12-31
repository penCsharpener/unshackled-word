namespace UnshackledWord.Application.Features.Dashboard;

/// <summary>Counted verses (all read-throughs and the active one) and card reviews of one local day.</summary>
public sealed record ActivityDayRecord(DateOnly Date, int Verses, int ActiveVerses, int Reviews);

public interface IActivityRepository
{
    /// <summary>True when Postgres knows the time zone name.</summary>
    Task<bool> TimeZoneExistsAsync(string timeZone, CancellationToken token = default);

    /// <summary>The user's days with activity up to and including <paramref name="now"/>'s local day, and that day.</summary>
    Task<(DateOnly Today, IReadOnlyList<ActivityDayRecord> Days)> GetDaysAsync(int userId, string timeZone, DateTimeOffset now, CancellationToken token = default);
}
