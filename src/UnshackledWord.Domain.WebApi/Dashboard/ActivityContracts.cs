namespace UnshackledWord.Domain.WebApi.Dashboard;

public sealed class GetActivityRequest
{
    /// <summary>IANA time zone of the browser, e.g. <c>Europe/Berlin</c>.</summary>
    public string? TimeZone { get; set; }
}

/// <summary>The signed-in user's activity (roadmap 0046.5).</summary>
public sealed class ActivityResponse
{
    public DateOnly Today { get; set; }

    /// <summary>28 entries ending today, oldest first.</summary>
    public List<ActivityDayDto> Days { get; set; } = [];

    public int CurrentStreak { get; set; }

    public int LongestStreak { get; set; }

    /// <summary>Of the active read-through; omitted when it cannot be said (see roadmap 0046).</summary>
    public ActivityPaceDto? Pace { get; set; }
}

public sealed class ActivityDayDto
{
    public DateOnly Date { get; set; }

    public int Verses { get; set; }

    public int Reviews { get; set; }
}

public sealed class ActivityPaceDto
{
    public double VersesPerDay { get; set; }

    /// <summary><c>yyyy-MM</c>.</summary>
    public string FinishMonth { get; set; } = "";
}
