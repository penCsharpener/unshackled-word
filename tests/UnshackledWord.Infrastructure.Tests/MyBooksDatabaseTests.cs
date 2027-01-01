using System.Data;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Infrastructure.Books;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0047.17 and 0047.18 against a real Postgres: the file of a user's own data, through the service from the bytes on. One rolled-back
/// transaction per test, fresh users. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class MyBooksDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Zone = "Europe/Berlin";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _mark = "x" + Guid.NewGuid().ToString("N")[..10];

    private sealed record Ctx(NpgsqlConnection C, NpgsqlTransaction T)
    {
        public Task<int> ScalarAsync(string sql, object? args = null) =>
            C.ExecuteScalarAsync<int>(new CommandDefinition(sql, args, T, cancellationToken: Ct));

        public Task ExecuteAsync(string sql, object? args = null) => C.ExecuteAsync(new CommandDefinition(sql, args, T, cancellationToken: Ct));

        public Task<int> NewUserAsync() => ScalarAsync("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = "my-books-" + Guid.NewGuid().ToString("N") });

        /// <summary>The service on this transaction; a preview or refusal is undone by a savepoint, as the repository's own transaction would be.</summary>
        public MyBooksService Service()
        {
            var repository = Substitute.For<IMyBooksRepository>();
            repository.ExportAsync(default, default).ReturnsForAnyArgs(call => MyBooksRepository.ExportAsync(C, T, call.ArgAt<int>(0), Ct));
            repository.ImportAsync(default, default!, default, default).ReturnsForAnyArgs(call =>
                MyBooksRepository.ImportAsync(C, T, call.ArgAt<int>(0), call.ArgAt<MyBooksData>(1), call.ArgAt<bool>(2), Ct));

            var readings = Substitute.For<IReadingRepository>();
            readings.TodayAsync(default!, default, default).ReturnsForAnyArgs(Task.FromResult(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(1))));
            var zones = Substitute.For<IActivityRepository>();
            zones.TimeZoneExistsAsync(default!, default).ReturnsForAnyArgs(Task.FromResult(true));

            return new MyBooksService(repository, readings, zones, TimeProvider.System);
        }

        public async Task<byte[]> ExportAsync(int user) => (await Service().ExportAsync(user, "1.0", Ct)).Response!.Content;

        public async Task<MyBooksImportResponse> ImportAsync(int user, byte[] file, bool preview = false)
        {
            var outcome = await Service().ImportAsync(user, file, preview, Zone, Ct);
            outcome.Problem.ShouldBeNull();

            return outcome.Response!;
        }
    }

    private static async Task WithTransactionAsync(Func<Ctx, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);

        await test(new Ctx(connection, transaction));

        await transaction.RollbackAsync(Ct);
    }

    private async Task<int> AddBookAsync(Ctx x, int user, string title)
    {
        var data = new MyBooksData([new FileBook(1, $"{title} {_mark}", "Sub", [new AuthorData($"Muster {_mark}", "J", null)],
            new PublisherData($"Verlag {_mark}", "Wien"), 1, 300, 2019, "2.", "About", [])], [], [], [], []);
        var plan = await LibraryRepository.PlanBooksAsync(x.C, x.T, data.Books, Ct);

        return (await LibraryRepository.AddBooksAsync(x.C, x.T, plan, user, Ct)).BookIds[0];
    }

    private static async Task<int> StartAsync(Ctx x, int user, int book, string state = ReadingStates.Open, DateOnly? due = null) =>
        (await ReadingRepository.CreateAsync(x.C, x.T, user, new NewReading(book, null, null, due, state), Zone, DateTimeOffset.UtcNow, Ct))
        .Reading!.Id;

    private static Task ReadAsync(Ctx x, int user, int reading, string? day, int from, int to) => ReadingRepository.AddEntryAsync(x.C, x.T, user,
        reading, new ReadingEntryData(day is null ? null : DateOnly.Parse(day), new PageRange(from, to)), Zone, DateTimeOffset.UtcNow, Ct);

    private static Task GoalAsync(Ctx x, int user, string name, params int[] books) => StudyGoalRepository.CreateAsync(x.C, x.T, user,
        new StudyGoalData(name, new DateOnly(2027, 3, 1), ReadingStates.Open, books), Zone, DateTimeOffset.UtcNow, Ct);

    /// <summary>
    /// Several readings of one book, a finished and a given-up one, entries "read before", an empty goal, a goal with two readings of one book and
    /// notes with and without a page.
    /// </summary>
    private async Task<(int User, int[] Books, Guid Note)> FillAsync(Ctx x)
    {
        var user = await x.NewUserAsync();
        var first = await AddBookAsync(x, user, "Alpha");
        var second = await AddBookAsync(x, user, "Beta");
        var noted = await AddBookAsync(x, user, "Gamma");

        var finished = await StartAsync(x, user, first);
        await ReadAsync(x, user, finished, null, 1, 50);
        await ReadAsync(x, user, finished, "2027-01-01", 51, 300);
        await x.ExecuteAsync("""UPDATE "unshackled-word"."BookReadings" SET "State" = 'finished', "ClosedOn" = DATE '2027-01-01' WHERE "Id" = @Id""",
            new { Id = finished });
        var open = await StartAsync(x, user, first, due: new DateOnly(2027, 2, 1));
        await ReadAsync(x, user, open, "2027-01-01", 1, 20);
        await ReadAsync(x, user, open, "2026-12-30", 21, 30);
        var abandoned = await StartAsync(x, user, second);
        await ReadAsync(x, user, abandoned, null, 1, 5);
        await x.ExecuteAsync("""UPDATE "unshackled-word"."BookReadings" SET "State" = 'abandoned', "ClosedOn" = DATE '2027-01-01' WHERE "Id" = @Id""",
            new { Id = abandoned });

        await GoalAsync(x, user, "Beide " + _mark, first);
        // as after a merge of books: a goal with two readings of one book
        await x.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StudyGoalReadings" ("GoalId", "ReadingId")
            SELECT g."Id", @finished FROM "unshackled-word"."StudyGoals" g WHERE g."UserId" = @user
            """, new { user, finished });
        await x.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StudyGoals" ("UserId", "Name", "DueDate", "State") VALUES (@user, 'Leer', DATE '2027-03-01', 'finished')
            """, new { user });

        var note = (await BookNoteRepository.CreateAsync(x.C, x.T, user, first, new BookNoteData(34, 36, 2, "Zu  Röm 8,28\n\n  😀 **fett**"), Ct))
            .Note!.Id;
        await BookNoteRepository.CreateAsync(x.C, x.T, user, noted, new BookNoteData(null, null, null, "Zum ganzen Buch"), Ct);

        return (user, [first, second, noted], note);
    }

    /// <summary>Everything of a file but its time, the notes in an order that does not depend on ids.</summary>
    private static string Comparable(byte[] file)
    {
        var json = JsonNode.Parse(file)!.AsObject();
        json.Remove("exportedAt");
        var books = json["books"]!.AsArray();
        var notes = json["notes"]!.AsArray().Select(n => n!.ToJsonString()).Order(StringComparer.Ordinal);

        return $"{books.ToJsonString()}\n{json["readings"]!.ToJsonString()}\n{json["goals"]!.ToJsonString()}\n{string.Join('\n', notes)}";
    }

    private static Task<int> CountAsync(Ctx x, int user) => x.ScalarAsync("""
        SELECT (SELECT count(*) FROM "unshackled-word"."BookReadings" WHERE "UserId" = @user)
             + (SELECT count(*) FROM "unshackled-word"."BookReadingEntries" e JOIN "unshackled-word"."BookReadings" r ON r."Id" = e."ReadingId"
                WHERE r."UserId" = @user)
             + (SELECT count(*) FROM "unshackled-word"."StudyGoals" WHERE "UserId" = @user)
             + (SELECT count(*) FROM "unshackled-word"."BookNotes" WHERE "UserId" = @user)
             + (SELECT count(*) FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @user)
        """, new { user });

    [Fact]
    public Task An_export_in_an_empty_account_gives_the_same_data_and_a_second_import_adds_nothing() => WithTransactionAsync(async x =>
    {
        var (source, books, _) = await FillAsync(x);
        var file = await x.ExportAsync(source);
        var text = Encoding.UTF8.GetString(file);
        text.ShouldNotContain("userId", Case.Insensitive);
        text.ShouldNotContain("@example.org");
        text.ShouldNotContain("bookId", Case.Insensitive);

        var target = await x.NewUserAsync();
        var preview = await x.ImportAsync(target, file, preview: true);
        (await CountAsync(x, target)).ShouldBe(0);

        var result = await x.ImportAsync(target, file);

        result.Dropped.ShouldBeEmpty();
        (result.AddedBooks, result.AddedReadings, result.AddedEntries, result.AddedGoals, result.AddedNotes).ShouldBe((0, 3, 5, 2, 2));
        (preview.AddedReadings, preview.AddedEntries, preview.AddedGoals, preview.AddedNotes).ShouldBe((3, 5, 2, 2));
        Comparable(await x.ExportAsync(target)).ShouldBe(Comparable(file));

        var again = await x.ImportAsync(target, file);

        (again.AddedBooks, again.AddedReadings, again.AddedGoals, again.AddedNotes).ShouldBe((0, 0, 0, 0));
        again.Dropped.Select(d => d.Reason).Distinct().ShouldBe(["readingExists", "goalExists", "noteExists"]);
        Comparable(await x.ExportAsync(target)).ShouldBe(Comparable(file));
        books.Length.ShouldBe(3);
    });

    [Fact]
    public Task Into_an_installation_without_the_books_they_are_added_with_the_user_as_creator() => WithTransactionAsync(async x =>
    {
        var (source, books, _) = await FillAsync(x);
        var file = await x.ExportAsync(source);
        await x.ExecuteAsync("""
            DELETE FROM "unshackled-word"."StudyGoals" WHERE "UserId" = @source;
            DELETE FROM "unshackled-word"."BookReadings" WHERE "UserId" = @source;
            DELETE FROM "unshackled-word"."BookNotes" WHERE "UserId" = @source;
            DELETE FROM "unshackled-word"."LibraryBooks" WHERE "Id" = ANY(@books)
            """, new { source, books });

        var target = await x.NewUserAsync();
        var preview = await x.ImportAsync(target, file, preview: true);
        var result = await x.ImportAsync(target, file);

        (result.AddedBooks, result.AddedReadings, result.AddedNotes, result.AddedAuthors, result.AddedPublishers).ShouldBe((3, 3, 2, 0, 0));
        preview.Titles.ShouldBe(result.Titles);
        (await x.ScalarAsync("""SELECT count(*) FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @target""", new { target }))
            .ShouldBe(3);
        Comparable(await x.ExportAsync(target)).ShouldBe(Comparable(file));
    });

    [Fact]
    public Task Nothing_of_another_user_is_read_or_changed_also_through_a_note_id() => WithTransactionAsync(async x =>
    {
        var (source, _, note) = await FillAsync(x);
        var file = await x.ExportAsync(source);
        var before = Comparable(file);
        var other = await x.NewUserAsync();
        Encoding.UTF8.GetString(await x.ExportAsync(other)).ShouldContain("\"readings\": []");

        // the file names the note id of the source, with another text
        var json = JsonNode.Parse(file)!;
        foreach (var n in json["notes"]!.AsArray()) n!["bodyMarkdown"] = "fremd";
        var result = await x.ImportAsync(other, Encoding.UTF8.GetBytes(json.ToJsonString()));

        result.AddedNotes.ShouldBe(2);
        Comparable(await x.ExportAsync(source)).ShouldBe(before);
        (await x.ScalarAsync("""SELECT count(*) FROM "unshackled-word"."BookNotes" WHERE "Id" = @note""", new { note })).ShouldBe(2);

        // back into the source: its own notes are kept, and the difference is said
        var back = await x.ImportAsync(source, Encoding.UTF8.GetBytes(json.ToJsonString()));
        back.Dropped.Where(d => d.Part == "note").Select(d => d.Reason).ShouldBe(["noteDiffers", "noteDiffers"]);
        Comparable(await x.ExportAsync(source)).ShouldBe(before);
    });

    [Fact]
    public Task A_dropped_reading_leaves_the_one_here_and_a_new_goal_takes_it() => WithTransactionAsync(async x =>
    {
        var (source, books, _) = await FillAsync(x);
        var file = await x.ExportAsync(source);
        var target = await x.NewUserAsync();
        var here = await StartAsync(x, target, books[0]);

        var result = await x.ImportAsync(target, file);

        result.Dropped.Count(d => d.Reason == "readingExists").ShouldBe(2);
        result.AddedReadings.ShouldBe(1);
        (await x.ScalarAsync("""
            SELECT count(*) FROM "unshackled-word"."StudyGoalReadings" gr JOIN "unshackled-word"."StudyGoals" g ON g."Id" = gr."GoalId"
            WHERE g."UserId" = @target AND gr."ReadingId" = @here
            """, new { target, here })).ShouldBe(1);
    });

    [Fact]
    public Task A_file_may_add_three_hundred_books() => WithTransactionAsync(async x =>
    {
        byte[] File(int count) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            format = "unshackled-word.my-books",
            formatVersion = 1,
            books = Enumerable.Range(1, count).Select(i => new
            {
                key = i, title = $"Band {i} {_mark}", authors = new[] { new { lastName = _mark } }, firstPage = 1, lastPage = 10,
            }),
            notes = Enumerable.Range(1, count).Select(i => new { id = Guid.NewGuid(), book = i, bodyMarkdown = "n" }),
        });

        var user = await x.NewUserAsync();

        var refused = await x.Service().ImportAsync(user, File(MyBooksLimits.MaxNewBooks + 1), false, Zone, Ct);

        refused.Problem!.Code.ShouldBe("tooManyNewBooks");
        (await CountAsync(x, user)).ShouldBe(0);
        (await x.ImportAsync(user, File(MyBooksLimits.MaxNewBooks))).AddedBooks.ShouldBe(300);
    });

    [Fact]
    public Task The_largest_file_takes_less_than_a_minute() => WithTransactionAsync(async x =>
    {
        const int bookCount = MyBooksLimits.MaxBooks;
        var creator = await x.NewUserAsync();
        var plan = await LibraryRepository.PlanBooksAsync(x.C, x.T, Enumerable.Range(1, bookCount)
            .Select(i => new FileBook(i, $"Band {i} {_mark}", null, [new AuthorData(_mark, null, null)], null, 1, 500, null, null, null, []))
            .ToList(), Ct);
        await LibraryRepository.AddBooksAsync(x.C, x.T, plan, creator, Ct);

        var perReading = MyBooksLimits.MaxEntries / MyBooksLimits.MaxReadings;
        var file = JsonSerializer.SerializeToUtf8Bytes(new
        {
            format = "unshackled-word.my-books",
            formatVersion = 1,
            books = Enumerable.Range(1, bookCount).Select(i => new
            {
                key = i, title = $"Band {i} {_mark}", authors = new[] { new { lastName = _mark } }, firstPage = 1, lastPage = 500,
            }),
            readings = Enumerable.Range(0, MyBooksLimits.MaxReadings).Select(i => new
            {
                key = i + 1, book = i % bookCount + 1, fromPage = 1, toPage = 500, state = i < bookCount ? "open" : "finished",
                closedOn = i < bookCount ? null : "2027-01-01",
                entries = Enumerable.Range(1, perReading).Select(p => new { readOn = "2027-01-01", fromPage = p, toPage = p }),
            }),
            goals = Enumerable.Range(0, MyBooksLimits.MaxGoals).Select(i => new
            {
                name = $"Ziel {i}", dueDate = "2027-03-01", state = "open", readings = Enumerable.Range(i * 10 + 1, 10),
            }),
            notes = Enumerable.Range(0, MyBooksLimits.MaxNotes).Select(i => new
            {
                id = Guid.NewGuid(), book = i % bookCount + 1, fromPage = 3, bodyMarkdown = new string('n', 500),
            }),
        });
        var user = await x.NewUserAsync();

        var watch = Stopwatch.StartNew();
        await x.ImportAsync(user, file, preview: true);
        var previewTime = watch.Elapsed;
        var result = await x.ImportAsync(user, file);
        var importTime = watch.Elapsed - previewTime;
        await x.ImportAsync(user, file);
        var againTime = watch.Elapsed - previewTime - importTime;
        var exported = await x.ExportAsync(user);
        var exportTime = watch.Elapsed - previewTime - importTime - againTime;

        TestContext.Current.TestOutputHelper!.WriteLine(
            $"file {file.Length} bytes, preview {previewTime}, import {importTime}, second import {againTime}, export {exportTime} "
            + $"({exported.Length} bytes)");

        (result.AddedBooks, result.AddedReadings, result.AddedEntries, result.AddedGoals, result.AddedNotes)
            .ShouldBe((0, MyBooksLimits.MaxReadings, MyBooksLimits.MaxEntries, MyBooksLimits.MaxGoals, MyBooksLimits.MaxNotes));
        importTime.ShouldBeLessThan(TimeSpan.FromSeconds(60));
    });
}
