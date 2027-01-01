using System.Text.Json;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>
/// Reads and checks the file of a user's own data, which can come from anywhere. The limits of the whole file come first; then every item is checked
/// with the validators of the normal endpoints, and a bad one is dropped with its place and what is wrong.
/// </summary>
public sealed class MyBooksFileReader
{
    private const string Invalid = "invalid";
    private const string BookInvalid = "bookInvalid";

    // what a wrong item is called that is no field of a request
    private const string Key = "key";
    private const string Book = "book";
    private const string ClosedOn = "closedOn";
    private const string NoteId = "noteId";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Earliest = new(1900, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly CreateBookNoteRequestValidator NoteValidator = new();

    // the time zone is checked once for the whole file
    private static readonly UpdateReadingRequestValidator ReadingValidator = new(Known);
    private static readonly ReadingEntryRequestValidator EntryValidator = new(Known);
    private static readonly UpdateStudyGoalRequestValidator GoalValidator = new(Known);

    private readonly LibraryFileBookReader _books;
    private readonly string _timeZone;
    private readonly DateOnly _today;
    private readonly DateTimeOffset _now;

    private readonly List<FileBook> _valid = [];
    private readonly Dictionary<int, string> _titles = [];
    private readonly Dictionary<int, int> _positions = [];
    private readonly Dictionary<int, (int Position, string? Title, string Field)> _invalid = [];
    private readonly HashSet<int> _reported = [];
    private readonly List<MyBooksImportDropped> _dropped = [];

    private MyBooksFileReader(TimeProvider time, string timeZone, DateOnly today)
    {
        _books = new LibraryFileBookReader(time);
        _timeZone = timeZone;
        _today = today;
        _now = time.GetUtcNow();
    }

    /// <summary>The checked data, or else the code the whole file is refused with.</summary>
    /// <param name="timeZone">A known one; <paramref name="today"/> is the day there.</param>
    public static async Task<(MyBooksData? Data, string Code)> ReadAsync(ReadOnlyMemory<byte> content, TimeProvider time, string timeZone,
        DateOnly today)
    {
        using var document = LibraryFileHead.Open(content, MyBooksFile.FormatName, MyBooksFile.CurrentVersion, out var code);
        if (document is null) return (null, code);

        var root = document.RootElement;
        if (!TryList(root, "books", out var books) || !TryList(root, "readings", out var readings)
            || !TryList(root, "goals", out var goals) || !TryList(root, "notes", out var notes))
        {
            return (null, LibraryErrorCodes.FileFormat);
        }

        if (books.Count > MyBooksLimits.MaxBooks) return (null, LibraryErrorCodes.TooManyBooks);
        if (readings.Count > MyBooksLimits.MaxReadings) return (null, LibraryErrorCodes.TooManyReadings);
        if (goals.Count > MyBooksLimits.MaxGoals) return (null, LibraryErrorCodes.TooManyGoals);
        if (notes.Count > MyBooksLimits.MaxNotes) return (null, LibraryErrorCodes.TooManyNotes);
        if (readings.Sum(r => (long)Entries(r).Count) > MyBooksLimits.MaxEntries) return (null, LibraryErrorCodes.TooManyEntries);

        var reader = new MyBooksFileReader(time, timeZone, today);
        reader.ReadBooks(books);
        var readingData = await reader.ReadReadingsAsync(readings);
        var goalData = await reader.ReadGoalsAsync(goals);
        var noteData = await reader.ReadNotesAsync(notes);

        return (new MyBooksData(reader._valid, readingData, goalData, noteData, reader._dropped), string.Empty);
    }

    private void ReadBooks(IReadOnlyList<JsonElement> books)
    {
        var position = 0;
        foreach (var element in books)
        {
            var valid = _books.TryRead(element, ++position, out var book, out var title, out var field);

            // without a key nothing can refer to it
            if (Number(element, Key) is not { } key) continue;

            if (_positions.ContainsKey(key) || _invalid.ContainsKey(key))
            {
                _dropped.Add(new MyBooksImportDropped(Book, position, title, Invalid, Key));
            }
            else if (valid)
            {
                _positions.Add(key, position);
                _valid.Add(book!);
                _titles.Add(position, book!.Title);
            }
            else
            {
                _invalid.Add(key, (position, title, field));
            }
        }
    }

    /// <summary>The position of the book of a reading or note; else the item is dropped, and with it, once, the book if that is what is wrong.</summary>
    private bool TryBook(int? key, string part, int position, out int book)
    {
        if (key is { } k && _positions.TryGetValue(k, out book)) return true;

        book = 0;
        if (key is { } bad && _invalid.TryGetValue(bad, out var invalid))
        {
            if (_reported.Add(bad))
            {
                _dropped.Add(new MyBooksImportDropped(Book, invalid.Position, invalid.Title, BookInvalid, invalid.Field));
            }

            _dropped.Add(new MyBooksImportDropped(part, position, invalid.Title, BookInvalid, invalid.Field));
        }
        else
        {
            _dropped.Add(new MyBooksImportDropped(part, position, null, Invalid, Book));
        }

        return false;
    }

    private async Task<IReadOnlyList<FileReading>> ReadReadingsAsync(IReadOnlyList<JsonElement> readings)
    {
        var result = new List<FileReading>();
        var keys = new HashSet<int>();
        var position = 0;
        foreach (var element in readings)
        {
            position++;
            if (!TryDeserialize<ReadingItem>(element, out var item))
            {
                Drop("reading", position, null, LibraryErrorCodes.Format);
                continue;
            }

            if (!TryBook(item.Book, "reading", position, out var book)) continue;

            var title = _titles[book];
            var request = new UpdateReadingRequest
            {
                FromPage = item.FromPage, ToPage = item.ToPage, DueDate = item.DueDate, State = item.State, TimeZone = _timeZone,
            };
            var checks = await ReadingValidator.ValidateAsync(request);
            var field = item.Key is not { } given || keys.Contains(given) ? Key
                : !checks.IsValid ? checks.Errors[0].ErrorCode
                : item.FromPage > item.ToPage ? LibraryErrorCodes.Pages
                : item.ClosedOn is null != (item.State == ReadingStates.Open) || item.ClosedOn > _today ? ClosedOn
                : null;
            if (field is not null)
            {
                Drop("reading", position, title, field);
                continue;
            }

            keys.Add(item.Key!.Value);
            var (entries, skipped) = await ReadEntriesAsync(Entries(element));
            result.Add(new FileReading(position, item.Key.Value, book, new PageRange(item.FromPage!.Value, item.ToPage!.Value), item.DueDate,
                item.State!, item.ClosedOn, Past(item.CreatedAt), entries, skipped));
        }

        return result;
    }

    private async Task<(IReadOnlyList<ReadingEntryData> Entries, int Skipped)> ReadEntriesAsync(IReadOnlyList<JsonElement> entries)
    {
        var result = new List<ReadingEntryData>(entries.Count);
        foreach (var element in entries)
        {
            if (!TryDeserialize<EntryItem>(element, out var item)) continue;

            // a reading may have been narrowed later, so its range is not asked
            var request = new ReadingEntryRequest
            {
                FromPage = item.FromPage, ToPage = item.ToPage, ReadOn = item.ReadOn, Before = item.ReadOn is null, TimeZone = _timeZone,
            };
            if (!(await EntryValidator.ValidateAsync(request)).IsValid || item.ReadOn > _today) continue;

            result.Add(new ReadingEntryData(item.ReadOn, new PageRange(item.FromPage!.Value, item.ToPage!.Value)));
        }

        return (result, entries.Count - result.Count);
    }

    private async Task<IReadOnlyList<FileGoal>> ReadGoalsAsync(IReadOnlyList<JsonElement> goals)
    {
        var result = new List<FileGoal>();
        var position = 0;
        foreach (var element in goals)
        {
            position++;
            if (!TryDeserialize<GoalItem>(element, out var item))
            {
                Drop("goal", position, null, LibraryErrorCodes.Format);
                continue;
            }

            var request = new UpdateStudyGoalRequest
            {
                Name = item.Name, DueDate = item.DueDate, State = item.State, BookIds = item.Readings ?? [], TimeZone = _timeZone,
            };
            var checks = await GoalValidator.ValidateAsync(request);
            var name = LibraryText.Clean(item.Name);
            if (!checks.IsValid)
            {
                Drop("goal", position, Cut(name, StudyGoalRules.MaxName), checks.Errors[0].ErrorCode);
                continue;
            }

            result.Add(new FileGoal(position, name!, item.DueDate!.Value, item.State!, Past(item.CreatedAt), request.BookIds));
        }

        return result;
    }

    private async Task<IReadOnlyList<FileNote>> ReadNotesAsync(IReadOnlyList<JsonElement> notes)
    {
        var result = new List<FileNote>();
        var position = 0;
        foreach (var element in notes)
        {
            position++;
            if (!TryDeserialize<NoteItem>(element, out var item))
            {
                Drop("note", position, null, LibraryErrorCodes.Format);
                continue;
            }

            if (!TryBook(item.Book, "note", position, out var book)) continue;

            var title = _titles[book];
            var request = new CreateBookNoteRequest
            {
                BookId = book, FromPage = item.FromPage, ToPage = item.ToPage, Line = item.Line, BodyMarkdown = item.BodyMarkdown,
            };
            var checks = await NoteValidator.ValidateAsync(request);
            var known = Guid.TryParse(item.Id, out var id) && id != Guid.Empty;
            if (!known || !checks.IsValid)
            {
                Drop("note", position, title, known ? checks.Errors[0].ErrorCode : NoteId);
                continue;
            }

            var data = new BookNoteData(item.FromPage, item.ToPage, item.Line, SaveBookNoteRequestValidator.CleanBody(item.BodyMarkdown));
            var created = Past(item.CreatedAt);
            result.Add(new FileNote(position, id, book, data, created, item.UpdatedAt is null ? created : Past(item.UpdatedAt)));
        }

        return result;
    }

    private void Drop(string part, int position, string? title, string field) =>
        _dropped.Add(new MyBooksImportDropped(part, position, title, Invalid, field));

    /// <summary>A time stamp of the file, cut to now; also kept from the ends of the calendar, which Postgres reads differently.</summary>
    private DateTimeOffset Past(DateTimeOffset? time) =>
        time is not { } given || given > _now ? _now : given < Earliest ? Earliest : given.ToUniversalTime();

    private static Task<bool> Known(string timeZone, CancellationToken token) => Task.FromResult(true);

    private static string? Cut(string? text, int length) => text is null || text.Length <= length
        ? text
        : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    /// <summary>A list that is missing is empty; one that is something else is not.</summary>
    private static bool TryList(JsonElement root, string name, out IReadOnlyList<JsonElement> list)
    {
        list = [];
        if (!root.TryGetProperty(name, out var property)) return true;
        if (property.ValueKind != JsonValueKind.Array) return false;

        list = property.EnumerateArray().ToList();

        return true;
    }

    // counted and read through the same property, so that the limit cannot be passed by another spelling
    private static IReadOnlyList<JsonElement> Entries(JsonElement reading) =>
        reading.ValueKind == JsonValueKind.Object && reading.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array
            ? entries.EnumerateArray().ToList()
            : [];

    private static int? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
            ? number
            : null;

    private static bool TryDeserialize<T>(JsonElement element, out T item)
        where T : class
    {
        item = null!;
        if (element.ValueKind != JsonValueKind.Object) return false;

        try
        {
            item = element.Deserialize<T>(Json)!;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // half of a surrogate pair is an InvalidOperationException
            return false;
        }

        return item is not null;
    }

    // entries are read one by one and are not part of it
    private sealed record ReadingItem(
        int? Key, int? Book, int? FromPage, int? ToPage, DateOnly? DueDate, string? State, DateOnly? ClosedOn, DateTimeOffset? CreatedAt);

    private sealed record EntryItem(DateOnly? ReadOn, int? FromPage, int? ToPage);

    private sealed record GoalItem(string? Name, DateOnly? DueDate, string? State, DateTimeOffset? CreatedAt, List<int>? Readings);

    private sealed record NoteItem(
        string? Id, int? Book, int? FromPage, int? ToPage, int? Line, string? BodyMarkdown, DateTimeOffset? CreatedAt, DateTimeOffset? UpdatedAt);
}
