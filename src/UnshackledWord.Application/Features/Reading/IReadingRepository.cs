namespace UnshackledWord.Application.Features.Reading;

/// <summary>Reading progress of one user (roadmap 0038). Every method filters by the user id.</summary>
public interface IReadingRepository
{
    /// <summary>Read verses between two verse ids (inclusive) of the given or the active read-through; null if the given one is not the user's.</summary>
    Task<ReadingChapter?> GetChapterAsync(int userId, int? passId, int fromHebRefId, int toHebRefId, CancellationToken token = default);

    /// <summary>Marks or unmarks verses in one transaction. Without <paramref name="passId"/> marking creates a read-through named "prefix N" if none is active.</summary>
    Task<ReadingMarkResult> MarkAsync(int userId, int? passId, IReadOnlyCollection<int> hebRefIds, bool read, string newPassPrefix, CancellationToken token = default);

    /// <summary>Like <c>MarkAsync</c> for every verse between the two ids; a range without verses is <c>UnknownVerse</c>.</summary>
    Task<ReadingMarkResult> MarkRangeAsync(int userId, int? passId, int fromHebRefId, int toHebRefId, bool read, string newPassPrefix, CancellationToken token = default);

    /// <summary>The user's read-throughs, oldest first.</summary>
    Task<IReadOnlyList<ReadingPass>> ListPassesAsync(int userId, CancellationToken token = default);

    /// <summary>Read and total verses per chapter; null if the read-through is not the user's.</summary>
    Task<ReadingOverview?> GetOverviewAsync(int userId, int passId, CancellationToken token = default);

    /// <summary>Creates a read-through and makes it the active one (the previous active one is deactivated) in one transaction.</summary>
    Task<ReadingPass> CreatePassAsync(int userId, string name, CancellationToken token = default);

    /// <summary>Renames, activates, finishes or reopens; null if the read-through is not the user's.</summary>
    Task<ReadingPass?> UpdatePassAsync(int userId, int passId, ReadingPassChange change, CancellationToken token = default);

    /// <summary>Deletes the read-through with all its ticks; false if it is not the user's.</summary>
    Task<bool> DeletePassAsync(int userId, int passId, CancellationToken token = default);
}
