using UnshackledWord.Domain.Models.Publications;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>A stored goal with the sum <see cref="BookProgress"/> calculates over its readings (roadmap 0047.7).</summary>
public static class StudyGoalNumbers
{
    /// <param name="today">The reader's day.</param>
    public static StudyGoalResponse Response(StoredStudyGoal goal, DateOnly today)
    {
        var progress = goal.Readings.Select(ReadingNumbers.Progress).ToList();
        var numbers = ReadingNumbers.Numbers(BookProgress.Sum(progress, goal.DueDate, today));
        if (goal.State != ReadingStates.Open)
        {
            numbers = numbers with { PerCalendarDay = null, PerReadingDay = null, NoForecast = null, Due = null };
        }

        var readings = goal.Readings.Select((reading, i) =>
        {
            var own = BookProgress.Calculate(progress[i], null, today);

            return new StudyGoalReadingResponse(reading.Id, reading.State, reading.FromPage, reading.ToPage, reading.DueDate,
                own.PagesTotal, own.PagesRead,
                new StudyGoalBookResponse(reading.Book.Id, reading.Book.Title, reading.Book.Subtitle, reading.Book.Authors),
                reading.State == ReadingStates.Open && reading.DueDate > goal.DueDate);
        }).ToList();

        return new StudyGoalResponse(goal.Id, goal.Name, goal.DueDate, goal.State, goal.CreatedAt, numbers, readings);
    }
}
