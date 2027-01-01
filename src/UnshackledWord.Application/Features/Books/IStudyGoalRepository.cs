namespace UnshackledWord.Application.Features.Books;

/// <summary>
/// The study goals of the users (roadmap 0047.7, migration 0092). Every method takes the user and sees only that user's goals and readings. A goal points
/// to readings; adding a book takes the open reading, otherwise the one closed last if it is finished, otherwise a new one. No write changes or deletes a
/// reading.
/// </summary>
public interface IStudyGoalRepository
{
    /// <summary>Open goals by due date, then the others, newest first. <paramref name="state"/> null lists all.</summary>
    Task<IReadOnlyList<StoredStudyGoal>> ListAsync(int userId, string? state, CancellationToken token = default);

    Task<StoredStudyGoal?> GetAsync(int userId, int id, CancellationToken token = default);

    /// <summary><paramref name="timeZone"/> and <paramref name="now"/> are those of the readings it starts.</summary>
    Task<StudyGoalWrite> CreateAsync(int userId, StudyGoalData goal, string timeZone, DateTimeOffset now, CancellationToken token = default);

    Task<StudyGoalWrite> UpdateAsync(int userId, int id, StudyGoalData goal, string timeZone, DateTimeOffset now, CancellationToken token = default);

    /// <summary>Removes the goal, not its readings; false if the user has no such goal.</summary>
    Task<bool> DeleteAsync(int userId, int id, CancellationToken token = default);
}
