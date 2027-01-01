namespace UnshackledWord.Application.Features.Books;

/// <summary>What a study goal is asked to be; <see cref="State"/> is one of <see cref="ReadingStates"/>.</summary>
public sealed record StudyGoalData(string Name, DateOnly DueDate, string State, IReadOnlyList<int> BookIds);

/// <summary>A goal as stored, with its readings by title of the book.</summary>
public sealed record StoredStudyGoal(
    int Id,
    string Name,
    DateOnly DueDate,
    string State,
    DateTimeOffset CreatedAt,
    IReadOnlyList<StoredReading> Readings);

public enum StudyGoalWriteStatus
{
    Ok,
    NotFound,
    UnknownBook,

    /// <summary>No book was given for a goal that needs one.</summary>
    NoBooks,

    /// <summary>More than the state of a closed goal was to change.</summary>
    Closed,
}

/// <param name="Goal">The stored goal after a create or update.</param>
public sealed record StudyGoalWrite(StudyGoalWriteStatus Status, StoredStudyGoal? Goal = null);
