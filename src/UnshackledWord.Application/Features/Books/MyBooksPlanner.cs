using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Which readings, goals and notes of a file are added (roadmap 0047.18), for the preview and the import alike. Writes nothing.</summary>
public static class MyBooksPlanner
{
    public static MyBooksDecisions Decide(MyBooksData data, MyBooksExisting existing)
    {
        var titles = data.Books.ToDictionary(b => b.Position, b => b.Title);
        var dropped = new List<MyBooksImportDropped>(data.Dropped);
        var readings = new List<(FileReading, int)>();

        // per key of the file what a goal gets for it
        var members = new Dictionary<int, GoalMember>();
        var open = new Dictionary<int, int>();

        foreach (var reading in data.Readings)
        {
            var book = existing.Targets[reading.Book];
            var reason = existing.ReadBooks.Contains(book) ? "readingExists"
                : reading.State == ReadingStates.Open && open.ContainsKey(book) ? "secondOpenReading"
                : null;

            if (reason is null)
            {
                readings.Add((reading, book));
                members[reading.Key] = new GoalMember(reading.Key, null);
                if (reading.State == ReadingStates.Open) open[book] = reading.Key;
                continue;
            }

            dropped.Add(new MyBooksImportDropped("reading", reading.Position, titles[reading.Book], reason));
            if (reason == "secondOpenReading") members[reading.Key] = new GoalMember(open[book], null);
            else if (existing.GoalReadings.TryGetValue(book, out var here)) members[reading.Key] = new GoalMember(null, here);
        }

        var goals = new List<AddedGoal>();
        var gaps = new List<MyBooksImportGoalGap>();
        var known = existing.Goals.Select(g => (g.Name.ToUpperInvariant(), g.DueDate)).ToHashSet();

        // only the goals that are here count: a file may hold two of the same name and date, and they stay two
        foreach (var goal in data.Goals)
        {
            if (known.Contains((goal.Name.ToUpperInvariant(), goal.DueDate)))
            {
                dropped.Add(new MyBooksImportDropped("goal", goal.Position, goal.Name, "goalExists"));
                continue;
            }

            var taken = goal.Readings.Where(members.ContainsKey).Select(key => members[key]).Distinct().ToList();
            var missing = goal.Readings.Count(key => !members.ContainsKey(key));
            if (goal.Readings.Count > 0 && taken.Count == 0)
            {
                dropped.Add(new MyBooksImportDropped("goal", goal.Position, goal.Name, "goalWithoutBooks"));
                continue;
            }

            goals.Add(new AddedGoal(goal, taken));
            if (missing > 0) gaps.Add(new MyBooksImportGoalGap(goal.Position, goal.Name, missing));
        }

        var notes = new List<(FileNote, int)>();
        var texts = new Dictionary<Guid, string>(existing.Notes);
        var counts = new Dictionary<int, int>(existing.NoteCounts);

        foreach (var note in data.Notes)
        {
            if (texts.TryGetValue(note.Id, out var text))
            {
                var same = SaveBookNoteRequestValidator.CleanBody(text) == note.Data.BodyMarkdown;
                dropped.Add(new MyBooksImportDropped("note", note.Position, titles[note.Book], same ? "noteExists" : "noteDiffers"));
                continue;
            }

            var book = existing.Targets[note.Book];
            var count = counts.GetValueOrDefault(book);
            if (count >= BookNoteRules.MaxNotesPerBook)
            {
                dropped.Add(new MyBooksImportDropped("note", note.Position, titles[note.Book], "invalid", LibraryErrorCodes.TooManyNotes));
                continue;
            }

            counts[book] = count + 1;
            texts.Add(note.Id, note.Data.BodyMarkdown);
            notes.Add((note, book));
        }

        return new MyBooksDecisions(readings, goals, notes, dropped, gaps);
    }
}
