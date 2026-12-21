namespace UnshackledWord.Application.Features.Reading;

/// <summary>Reading progress of one user (roadmap 0038). Every method filters by the user id.</summary>
public interface IReadingRepository
{
    /// <summary>Read verses between two verse ids (inclusive) of the given or the active read-through; null if the given one is not the user's.</summary>
    Task<ReadingChapter?> GetChapterAsync(int userId, int? passId, int fromHebRefId, int toHebRefId, CancellationToken token = default);

    /// <summary>Marks or unmarks verses in one transaction. Without <paramref name="passId"/> marking creates a read-through named "prefix N" if none is active.</summary>
    Task<ReadingMarkResult> MarkAsync(int userId, int? passId, IReadOnlyCollection<int> hebRefIds, bool read, string newPassPrefix, CancellationToken token = default);
}
