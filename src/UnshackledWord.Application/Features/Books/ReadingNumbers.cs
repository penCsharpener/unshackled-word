using UnshackledWord.Domain.Models.Publications;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>A stored reading with what <see cref="BookProgress"/> calculates from it (roadmap 0047.6).</summary>
public static class ReadingNumbers
{
    /// <param name="reading">With its entries in the order they were recorded.</param>
    /// <param name="today">The reader's day.</param>
    /// <param name="detail">With the entries and the next page, as for a single reading.</param>
    public static ReadingResponse Response(StoredReading reading, DateOnly today, bool detail)
    {
        var progress = Progress(reading);
        var entries = progress.Entries;
        var state = progress.State;
        var result = BookProgress.Calculate(progress, reading.DueDate, today);

        var response = new ReadingResponse(reading.Id, reading.State, reading.FromPage, reading.ToPage, reading.DueDate, reading.ClosedOn,
            reading.CreatedAt, reading.Book, Numbers(result));
        if (!detail) return response;

        var added = BookProgress.NewPagesPerEntry(reading.FromPage, reading.ToPage, entries);

        return response with
        {
            Entries = reading.Entries
                .Select((e, i) => new ReadingEntryResponse(e.Id, e.ReadOn, e.ReadOn is null ? true : null, e.FromPage, e.ToPage, added[i]))
                // Null sorts last here: "vorher gelesen" is the oldest.
                .OrderByDescending(e => e.ReadOn)
                .ThenByDescending(e => e.Id)
                .ToList(),
            NextPage = state == ProgressState.Finished ? null : BookProgress.NextPage(reading.FromPage, reading.ToPage, entries),
        };
    }

    /// <summary>A stored reading as <see cref="BookProgress"/> takes it.</summary>
    internal static ProgressReading Progress(StoredReading reading)
    {
        var entries = reading.Entries.Select(e => new ProgressEntry(e.ReadOn, e.FromPage, e.ToPage)).ToList();
        var state = reading.State switch
        {
            ReadingStates.Open => ProgressState.Open,
            ReadingStates.Finished => ProgressState.Finished,
            ReadingStates.Abandoned => ProgressState.Abandoned,
            _ => throw new InvalidOperationException($"Unknown state: {reading.State}."),
        };

        return new ProgressReading(reading.FromPage, reading.ToPage, state, entries);
    }

    internal static ReadingNumbersResponse Numbers(ProgressResult result) => new(
        result.PagesTotal,
        result.PagesRead,
        result.PagesRemaining,
        result.ReadingDays,
        Speed(result.PerCalendarDay),
        Speed(result.PerReadingDay),
        result.NoForecast switch
        {
            NoForecastReason.TooFewReadingDays => "tooFewReadingDays",
            NoForecastReason.NoRecentReading => "noRecentReading",
            NoForecastReason.TooFarAhead => "tooFarAhead",
            _ => null,
        },
        result.Due is { } due ? new ReadingDueResponse(due.On, due.PagesPerDay, due.Today, due.OverdueDays) : null);

    private static ReadingSpeedResponse? Speed(ProgressSpeed? speed) => speed is null ? null : new ReadingSpeedResponse(speed.Pages, speed.FinishOn);
}
