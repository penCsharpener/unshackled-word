using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>
/// The readings of the users (roadmap 0047.4, migration 0092). Every method takes the user and sees only that user's readings. <c>now</c> and the IANA
/// <c>timeZone</c> give today: the day a reading is closed on and the last day an entry may have.
/// </summary>
public interface IReadingRepository
{
    /// <summary>Open readings by latest activity, then closed ones by the day they were closed, newest first. <paramref name="state"/> null lists all.</summary>
    Task<IReadOnlyList<StoredReading>> ListAsync(int userId, string? state, CancellationToken token = default);

    Task<StoredReading?> GetAsync(int userId, int id, CancellationToken token = default);

    /// <summary>The open reading of the book, otherwise the one closed last.</summary>
    Task<BookReadingReference?> FindForBookAsync(int userId, int bookId, CancellationToken token = default);

    Task<ReadingWrite> CreateAsync(int userId, NewReading reading, string timeZone, DateTimeOffset now, CancellationToken token = default);

    Task<ReadingWrite> UpdateAsync(int userId, int id, ReadingChange change, string timeZone, DateTimeOffset now, CancellationToken token = default);

    /// <summary>Removes the reading with its entries; false if the user has no such reading.</summary>
    Task<bool> DeleteAsync(int userId, int id, CancellationToken token = default);

    Task<DateOnly> TodayAsync(string timeZone, DateTimeOffset now, CancellationToken token = default);

    /// <summary>Records pages in an open reading of the user.</summary>
    Task<ReadingWrite> AddEntryAsync(int userId, int id, ReadingEntryData entry, string timeZone, DateTimeOffset now, CancellationToken token = default);

    Task<ReadingWrite> UpdateEntryAsync(int userId, int id, int entryId, ReadingEntryData entry, string timeZone, DateTimeOffset now,
        CancellationToken token = default);

    Task<ReadingWrite> DeleteEntryAsync(int userId, int id, int entryId, CancellationToken token = default);
}
