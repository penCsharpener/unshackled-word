using System.Text;
using Shouldly;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using Xunit;

namespace UnshackledWord.Application.Tests.Features.Books;

/// <summary>Roadmap 0047.18: the checks of the file of a user's own data, and which of its items are added.</summary>
public class MyBooksFileTests
{
    private const string Book = """{"key":1,"title":"Dogmatik","authors":[{"lastName":"Muster"}],"firstPage":1,"lastPage":300}""";
    private static readonly DateOnly Today = new(2027, 1, 10);

    private static async Task<(MyBooksData? Data, string Code)> ReadAsync(string books = Book, string readings = "", string goals = "",
        string notes = "", string head = "\"format\":\"unshackled-word.my-books\",\"formatVersion\":1")
    {
        var json = $$"""{{{head}},"books":[{{books}}],"readings":[{{readings}}],"goals":[{{goals}}],"notes":[{{notes}}]}""";

        return await MyBooksFileReader.ReadAsync(Encoding.UTF8.GetBytes(json), TimeProvider.System, "Europe/Berlin", Today);
    }

    private static string Reading(int key, string state = "open", string more = "", int book = 1, string entries = "") =>
        $$"""{"key":{{key}},"book":{{book}},"fromPage":1,"toPage":300,"state":"{{state}}"{{more}},"entries":[{{entries}}]}""";

    private static string Goal(string name, string readings, string state = "open") =>
        $$"""{"name":"{{name}}","dueDate":"2027-02-15","state":"{{state}}","readings":[{{readings}}]}""";

    private static string Note(Guid id, string body = "Text", string more = "", int book = 1) =>
        $$"""{"id":"{{id}}","book":{{book}},"bodyMarkdown":"{{body}}"{{more}}}""";

    private static MyBooksExisting Existing(MyBooksData data, IReadOnlySet<int>? readBooks = null,
        IReadOnlyDictionary<int, int>? goalReadings = null, IReadOnlyList<(string, DateOnly)>? goals = null,
        IReadOnlyDictionary<Guid, string>? notes = null, IReadOnlyDictionary<int, int>? counts = null) =>
        new(data.Books.ToDictionary(b => b.Position, b => b.Position + 100), readBooks ?? new HashSet<int>(),
            goalReadings ?? new Dictionary<int, int>(), goals ?? [], notes ?? new Dictionary<Guid, string>(), counts ?? new Dictionary<int, int>());

    [Theory]
    [InlineData("\"format\":\"unshackled-word.library\",\"formatVersion\":1", "fileFormat")]
    [InlineData("\"format\":\"unshackled-word.my-books\",\"formatVersion\":2", "fileVersion")]
    [InlineData("\"format\":\"unshackled-word.my-books\"", "fileVersion")]
    [InlineData("\"format\":\"\\ud800\",\"formatVersion\":1", "fileFormat")]
    [InlineData("\"\\ud800format\":1,\"formatVersion\":1", "fileFormat")]
    public async Task A_wrong_head_refuses_the_file(string head, string code)
    {
        (await ReadAsync(head: head)).Code.ShouldBe(code);
    }

    [Fact]
    public async Task The_limits_of_the_whole_file_come_first()
    {
        static string Many(int count, string item = "1") => string.Join(',', Enumerable.Repeat(item, count));

        (await ReadAsync(books: Many(MyBooksLimits.MaxBooks + 1))).Code.ShouldBe("tooManyBooks");
        (await ReadAsync(readings: Many(MyBooksLimits.MaxReadings + 1))).Code.ShouldBe("tooManyReadings");
        (await ReadAsync(goals: Many(MyBooksLimits.MaxGoals + 1))).Code.ShouldBe("tooManyGoals");
        (await ReadAsync(notes: Many(MyBooksLimits.MaxNotes + 1))).Code.ShouldBe("tooManyNotes");
        var entries = "{\"entries\":[" + Many(MyBooksLimits.MaxEntries / 2 + 1) + "]}";
        (await ReadAsync(readings: Many(2, entries))).Code.ShouldBe("tooManyEntries");
    }

    [Theory]
    [InlineData("""{"key":1,"book":1,"fromPage":0,"toPage":3,"state":"open"}""", "pages")]
    [InlineData("""{"key":1,"book":1,"fromPage":5,"toPage":3,"state":"open"}""", "pages")]
    [InlineData("""{"key":1,"book":1,"fromPage":1,"toPage":10001,"state":"open"}""", "pages")]
    [InlineData("""{"key":1,"book":1,"fromPage":1,"toPage":3,"state":"paused"}""", "state")]
    [InlineData("""{"key":1,"book":1,"fromPage":1,"toPage":3,"state":"finished"}""", "closedOn")]
    [InlineData("""{"key":1,"book":1,"fromPage":1,"toPage":3,"state":"open","closedOn":"2027-01-01"}""", "closedOn")]
    [InlineData("""{"key":1,"book":1,"fromPage":1,"toPage":3,"state":"finished","closedOn":"2027-01-11"}""", "closedOn")]
    [InlineData("""{"book":1,"fromPage":1,"toPage":3,"state":"open"}""", "key")]
    [InlineData("""{"key":1,"book":7,"fromPage":1,"toPage":3,"state":"open"}""", "book")]
    [InlineData("""{"key":1,"book":1,"fromPage":"one","toPage":3,"state":"open"}""", "format")]
    [InlineData("""{"key":1,"book":1,"fromPage":1,"toPage":3,"state":"\ud800"}""", "format")]
    [InlineData("null", "format")]
    public async Task A_bad_reading_is_dropped_with_its_place(string reading, string field)
    {
        var data = (await ReadAsync(readings: reading)).Data!;

        data.Readings.ShouldBeEmpty();
        var dropped = data.Dropped.ShouldHaveSingleItem();
        (dropped.Part, dropped.Position, dropped.Reason, dropped.Field).ShouldBe(("reading", 1, "invalid", field));
    }

    [Fact]
    public async Task Bad_entries_are_left_out_and_counted()
    {
        const string entries = """
            {"readOn":"2027-01-10","fromPage":1,"toPage":5},{"fromPage":6,"toPage":7},{"readOn":"2027-01-11","fromPage":1,"toPage":5},
            {"fromPage":9,"toPage":8},{"readOn":"nonsense","fromPage":1,"toPage":5},{"fromPage":1},{"fromPage":290,"toPage":400},5
            """;

        var reading = (await ReadAsync(readings: Reading(1, entries: entries))).Data!.Readings.ShouldHaveSingleItem();

        // pages beyond the range or the book are kept: both may have been narrowed later
        reading.Entries.Select(e => e.Pages.From).ShouldBe([1, 6, 290]);
        reading.SkippedEntries.ShouldBe(5);
        reading.CreatedAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task An_invalid_book_takes_its_readings_and_notes_and_an_unused_one_is_ignored()
    {
        const string books = """
            {"key":1,"title":"Kaputt","authors":[],"firstPage":1,"lastPage":3},{"key":2,"title":"Unbenutzt","authors":[],"firstPage":1,"lastPage":3}
            """;

        var data = (await ReadAsync(books, Reading(1), notes: Note(Guid.NewGuid()))).Data!;

        data.Dropped.Select(d => (d.Part, d.Reason, d.Field, d.Title)).ShouldBe(
        [
            ("book", "bookInvalid", "authors", "Kaputt"), ("reading", "bookInvalid", "authors", "Kaputt"),
            ("note", "bookInvalid", "authors", "Kaputt"),
        ]);
    }

    [Theory]
    [InlineData(""" {"id":"x","book":1,"bodyMarkdown":"T"} """, "noteId")]
    [InlineData(""" {"id":"00000000-0000-0000-0000-000000000000","book":1,"bodyMarkdown":"T"} """, "noteId")]
    [InlineData(""" {"id":"8f0c0000-0000-0000-0000-000000000001","book":1,"bodyMarkdown":" "} """, "body")]
    [InlineData(""" {"id":"8f0c0000-0000-0000-0000-000000000001","book":1,"bodyMarkdown":"T","line":3} """, "line")]
    [InlineData(""" {"id":"8f0c0000-0000-0000-0000-000000000001","book":1,"bodyMarkdown":"T","fromPage":3,"toPage":2} """, "toPage")]
    public async Task A_bad_note_is_dropped(string note, string field)
    {
        var data = (await ReadAsync(notes: note)).Data!;

        data.Notes.ShouldBeEmpty();
        data.Dropped.ShouldHaveSingleItem().Field.ShouldBe(field);
    }

    [Fact]
    public async Task A_goal_has_the_rules_of_the_form()
    {
        var goals = string.Join(',', Goal("  ", "1"), Goal("Doppelt", "1,1"), Goal("Viele", string.Join(',', Enumerable.Range(1, 51))),
            Goal(new string('n', 121), ""), Goal(" Leer ", ""));

        var data = (await ReadAsync(goals: goals)).Data!;

        data.Goals.ShouldHaveSingleItem().Name.ShouldBe("Leer");
        data.Dropped.Select(d => d.Field).ShouldBe(["name", "duplicateBook", "books", "name"]);
    }

    [Fact]
    public async Task A_book_that_was_read_here_takes_no_reading_and_the_goal_takes_the_one_here()
    {
        var data = (await ReadAsync(readings: Reading(1) + "," + Reading(2, "finished", ",\"closedOn\":\"2027-01-01\""),
            goals: Goal("Ziel", "1,2,9"))).Data!;

        var result = MyBooksPlanner.Decide(data, Existing(data, new HashSet<int> { 101 }, new Dictionary<int, int> { [101] = 77 }));

        result.Readings.ShouldBeEmpty();
        result.Dropped.Select(d => d.Reason).ShouldBe(["readingExists", "readingExists"]);
        result.Goals.ShouldHaveSingleItem().Members.ShouldBe([new GoalMember(null, 77)]);
        result.IncompleteGoals.ShouldBe([new MyBooksImportGoalGap(1, "Ziel", 1)]);

        // the only reading here is a given-up one: a goal would have to start one
        var without = MyBooksPlanner.Decide(data, Existing(data, new HashSet<int> { 101 }));
        without.Goals.ShouldBeEmpty();
        without.Dropped.Last().Reason.ShouldBe("goalWithoutBooks");
    }

    [Fact]
    public async Task Only_one_reading_of_a_book_is_open()
    {
        var data = (await ReadAsync(readings: Reading(1) + "," + Reading(2), goals: Goal("Ziel", "2"))).Data!;

        var result = MyBooksPlanner.Decide(data, Existing(data));

        result.Readings.ShouldHaveSingleItem().Reading.Key.ShouldBe(1);
        result.Dropped.ShouldHaveSingleItem().Reason.ShouldBe("secondOpenReading");
        result.Goals.ShouldHaveSingleItem().Members.ShouldBe([new GoalMember(1, null)]);
    }

    [Fact]
    public async Task A_goal_with_the_name_and_date_of_one_here_is_kept_but_two_of_the_file_stay_two()
    {
        var data = (await ReadAsync(goals: string.Join(',', Goal("ziel", ""), Goal("Neu", ""), Goal("Neu", "")))).Data!;

        var result = MyBooksPlanner.Decide(data, Existing(data, goals: [("ZIEL", new DateOnly(2027, 2, 15))]));

        result.Goals.Count.ShouldBe(2);
        result.Dropped.ShouldHaveSingleItem().Reason.ShouldBe("goalExists");
    }

    [Fact]
    public async Task A_note_here_is_kept_and_the_limit_counts_the_notes_here()
    {
        Guid same = Guid.NewGuid(), other = Guid.NewGuid(), added = Guid.NewGuid(), over = Guid.NewGuid();
        var notes = string.Join(',', Note(same, "a\\r\\nb"), Note(other, "neu"), Note(added), Note(over), Note(added));
        var data = (await ReadAsync(notes: notes)).Data!;

        var result = MyBooksPlanner.Decide(data, Existing(data,
            notes: new Dictionary<Guid, string> { [same] = "a\nb", [other] = "alt" },
            counts: new Dictionary<int, int> { [101] = BookNoteRules.MaxNotesPerBook - 1 }));

        result.Notes.ShouldHaveSingleItem().Note.Id.ShouldBe(added);
        result.Dropped.Select(d => (d.Reason, d.Field))
            .ShouldBe([("noteExists", null), ("noteDiffers", null), ("invalid", "tooManyNotes"), ("noteExists", null)]);
    }
}
