using System.Text;
using System.Text.Json;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Features.Books;

/// <summary>Export and import of a user's own data (roadmap 0047.17 and 0047.18). The user is always the signed-in one.</summary>
public sealed class MyBooksService
{
    private readonly IMyBooksRepository _repository;
    private readonly IReadingRepository _readings;
    private readonly IActivityRepository _timeZones;
    private readonly TimeProvider _time;

    public MyBooksService(IMyBooksRepository repository, IReadingRepository readings, IActivityRepository timeZones, TimeProvider time)
    {
        _repository = repository;
        _readings = readings;
        _timeZones = timeZones;
        _time = time;
    }

    /// <summary><c>my-books-YYYYMMDD-HHmmss.json</c>, or the code of the import limit the data is beyond.</summary>
    public async Task<LibraryOutcome<FileDownload>> ExportAsync(int userId, string appVersion, CancellationToken token = default)
    {
        var stored = await _repository.ExportAsync(userId, token);
        var refusal = stored.Books.Count > MyBooksLimits.MaxBooks ? LibraryErrorCodes.TooManyBooks
            : stored.Readings.Count > MyBooksLimits.MaxReadings ? LibraryErrorCodes.TooManyReadings
            : stored.Readings.Sum(r => r.Entries.Count) > MyBooksLimits.MaxEntries ? LibraryErrorCodes.TooManyEntries
            : stored.Goals.Count > MyBooksLimits.MaxGoals ? LibraryErrorCodes.TooManyGoals
            : stored.Notes.Count > MyBooksLimits.MaxNotes ? LibraryErrorCodes.TooManyNotes
            : null;
        if (refusal is not null) return Refused<FileDownload>(LibraryStatus.Conflict, refusal);

        var now = _time.GetUtcNow().UtcDateTime;
        var file = File(stored, now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)), appVersion);

        var content = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(file, LibraryTransferService.Json) + "\n");
        if (content.Length > MyBooksLimits.MaxFileBytes) return Refused<FileDownload>(LibraryStatus.Conflict, LibraryErrorCodes.FileTooLarge);

        return LibraryOutcome<FileDownload>.Ok(
            new FileDownload(content, $"my-books-{now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)}.json"));
    }

    /// <summary>The file is untrusted. The caller checks <see cref="MyBooksLimits.MaxFileBytes"/> before reading it into memory.</summary>
    public async Task<LibraryOutcome<MyBooksImportResponse>> ImportAsync(int userId, ReadOnlyMemory<byte> content, bool preview, string? timeZone,
        CancellationToken token = default)
    {
        if (content.Length > MyBooksLimits.MaxFileBytes) return Refused(LibraryErrorCodes.FileTooLarge);
        if (string.IsNullOrEmpty(timeZone) || !GetActivityRequestValidator.IsIana(timeZone)
            || !await _timeZones.TimeZoneExistsAsync(timeZone, token))
        {
            return Refused(LibraryErrorCodes.TimeZone);
        }

        var today = await _readings.TodayAsync(timeZone, _time.GetUtcNow(), token);
        var (data, code) = await MyBooksFileReader.ReadAsync(content, _time, timeZone, today);
        if (data is null) return Refused(code);

        var result = await _repository.ImportAsync(userId, data, preview, token);
        if (result.Refusal is { } refusal) return Refused(refusal);

        var decisions = result.Decisions;

        return LibraryOutcome<MyBooksImportResponse>.Ok(new MyBooksImportResponse(
            preview,
            result.Titles.Count,
            result.AddedAuthors,
            result.AddedPublishers,
            result.Titles,
            decisions.Readings.Count,
            decisions.Readings.Sum(r => r.Reading.Entries.Count),
            decisions.Readings.Sum(r => r.Reading.SkippedEntries),
            decisions.Goals.Count,
            decisions.Notes.Count,
            decisions.Dropped.OrderBy(d => Order(d.Part)).ThenBy(d => d.Position).ToList(),
            decisions.IncompleteGoals));
    }

    private static MyBooksFile File(MyBooksStored stored, DateTime exportedAt, string appVersion)
    {
        var books = stored.Books.Select((b, i) => (b.Id, Key: i + 1)).ToDictionary(b => b.Id, b => b.Key);
        var ordered = stored.Readings.OrderBy(r => r.Id).ToList();
        var readings = ordered.Select((r, i) => (r.Id, Key: i + 1)).ToDictionary(r => r.Id, r => r.Key);

        return new MyBooksFile(
            MyBooksFile.FormatName,
            MyBooksFile.CurrentVersion,
            exportedAt,
            appVersion,
            stored.Books.Select(b => Book(b.Book, books[b.Id])).ToList(),
            ordered.Select(r => new MyBooksFileReading(readings[r.Id], books[r.Book.Id], r.FromPage, r.ToPage, r.DueDate, r.State, r.ClosedOn,
                r.CreatedAt, r.Entries.Select(e => new MyBooksFileEntry(e.ReadOn, e.FromPage, e.ToPage)).ToList())).ToList(),
            stored.Goals.OrderBy(g => g.Id).Select(g => new MyBooksFileGoal(g.Name, g.DueDate, g.State, g.CreatedAt,
                g.Readings.Select(r => readings[r.Id]).Order().ToList())).ToList(),
            stored.Notes.Select(n => new MyBooksFileNote(n.Id, books[n.BookId], n.Data.FromPage, n.Data.ToPage, n.Data.Line, n.Data.BodyMarkdown,
                n.CreatedAt, n.UpdatedAt)).ToList());
    }

    private static MyBooksFileBook Book(LibraryFileBook book, int key) => new()
    {
        Key = key,
        Title = book.Title,
        Subtitle = book.Subtitle,
        Authors = book.Authors,
        Publisher = book.Publisher,
        FirstPage = book.FirstPage,
        LastPage = book.LastPage,
        Year = book.Year,
        Edition = book.Edition,
        Description = book.Description,
        Isbns = book.Isbns,
    };

    private static int Order(string part) => part switch
    {
        "book" => 0,
        "reading" => 1,
        "goal" => 2,
        _ => 3,
    };

    private static LibraryOutcome<T> Refused<T>(LibraryStatus status, string code)
        where T : class => LibraryOutcome<T>.Refused(status, code);

    private static LibraryOutcome<MyBooksImportResponse> Refused(string code) => Refused<MyBooksImportResponse>(LibraryStatus.Invalid, code);
}
