using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Values of <c>BookReadings.State</c> and of the <c>state</c> fields.</summary>
public static class ReadingStates
{
    public const string Open = "open";

    /// <summary>Marked as read.</summary>
    public const string Finished = "finished";

    /// <summary>Given up.</summary>
    public const string Abandoned = "abandoned";

    public static bool IsKnown(string? state) => state is Open or Finished or Abandoned;
}

public sealed record PageRange(int From, int To)
{
    public bool Contains(PageRange other) => other.From >= From && other.To <= To;
}

/// <summary>What a new reading is asked to be; <see cref="State"/> is open or finished.</summary>
public sealed record NewReading(int BookId, int? FromPage, int? ToPage, DateOnly? DueDate, string State);

/// <summary>What a reading is asked to become.</summary>
public sealed record ReadingChange(PageRange Pages, DateOnly? DueDate, string State);

public enum ReadingWriteStatus
{
    Ok,
    NotFound,
    UnknownBook,
    OutsideBook,
    Closed,
    OpenExists,
}

/// <param name="Reading">The stored reading after a create or update.</param>
/// <param name="OpenId">The open reading of the book (<see cref="ReadingWriteStatus.OpenExists"/>).</param>
public sealed record ReadingWrite(ReadingWriteStatus Status, ReadingResponse? Reading = null, int? OpenId = null);
