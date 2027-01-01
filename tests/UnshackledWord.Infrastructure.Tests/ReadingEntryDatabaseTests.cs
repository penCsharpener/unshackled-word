using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Infrastructure.Books;
using UnshackledWord.Infrastructure.Dashboard;
using UnshackledWord.Infrastructure.Repositories;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0047.5 and 0047.6 against a real Postgres: <see cref="ReadingService"/> over <see cref="ReadingRepository"/>. The service opens its own
/// connections, so the rows are committed and removed again. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class ReadingEntryDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Zone = "Europe/Berlin";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Clock : TimeProvider
    {
        /// <summary>Thursday noon.</summary>
        public DateTimeOffset Now { get; set; } = new(2027, 1, 7, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Ctx(ReadingService Service, Clock Clock, int UserA, int UserB, int BookId)
    {
        public Task<LibraryOutcome<ReadingResponse>> AddAsync(int id, int from, int to, string? day, int? userId = null, string zone = Zone) =>
            Service.AddEntryAsync(userId ?? UserA, Request(id, 0, from, to, day, zone), Ct);

        public Task<LibraryOutcome<ReadingResponse>> ReplaceAsync(int id, int entryId, int from, int to, string? day, int? userId = null) =>
            Service.UpdateEntryAsync(userId ?? UserA, Request(id, entryId, from, to, day, Zone), Ct);

        public Task<LibraryOutcome<ReadingResponse>> RemoveAsync(int id, int entryId, int? userId = null) =>
            Service.DeleteEntryAsync(userId ?? UserA, new DeleteReadingEntryRequest { Id = id, EntryId = entryId, TimeZone = Zone }, Ct);

        public async Task<ReadingResponse> GetAsync(int id, string zone = Zone) =>
            (await Service.GetAsync(UserA, new GetReadingRequest { Id = id, TimeZone = zone }, Ct)).Response!;

        public async Task<ReadingResponse> StartAsync(DateOnly? due = null) => (await Service.CreateAsync(UserA,
            new CreateReadingRequest { BookId = BookId, DueDate = due, TimeZone = Zone }, Ct)).Response!;

        public async Task<ReadingResponse> StateAsync(int id, string state, DateOnly? due = null) => (await Service.UpdateAsync(UserA, id,
            new UpdateReadingRequest { FromPage = 1, ToPage = 300, State = state, DueDate = due, TimeZone = Zone }, Ct)).Response!;

        private static ReadingEntryRequest Request(int id, int entryId, int from, int to, string? day, string zone) => new()
        {
            Id = id, EntryId = entryId, FromPage = from, ToPage = to, Before = day is null ? true : null,
            ReadOn = day is null ? null : DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), TimeZone = zone,
        };
    }

    private static async Task WithDataAsync(Func<Ctx, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        async Task<NpgsqlConnection> OpenAsync()
        {
            var opened = new NpgsqlConnection(connectionString);
            await opened.OpenAsync(Ct);
            return opened;
        }

        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ => (IDbConnection)await OpenAsync());
        await using var connection = await OpenAsync();

        var tag = Guid.NewGuid().ToString("N")[..12];
        const string user = """
                            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
                            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
                            RETURNING "Id"
                            """;
        var a = await connection.QuerySingleAsync<int>(user, new { Name = "entry-a-" + tag });
        var b = await connection.QuerySingleAsync<int>(user, new { Name = "entry-b-" + tag });
        try
        {
            var library = new LibraryRepository(factory, new AdminLogRepository(null!));
            var caller = new LibraryCaller(a, false);
            var author = (await library.CreateAuthorAsync(caller, new AuthorData("Entry" + tag, null, null), Ct)).Entry!.Id;
            var book = (await library.CreateBookAsync(caller,
                new BookData("Entries " + tag, null, [author], null, 1, 300, null, null, null, []), Ct)).Entry!.Id;
            var clock = new Clock();
            var service = new ReadingService(new ReadingRepository(factory), new ActivityRepository(factory), clock);

            await test(new Ctx(service, clock, a, b, book));
        }
        finally
        {
            // The entries go with the readings (cascade).
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."BookReadings" WHERE "UserId" IN (@a, @b);
                DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @a;
                DELETE FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = @a;
                DELETE FROM "unshackled-word"."Users" WHERE "Id" IN (@a, @b);
                """, new { a, b });
        }
    }

    [Fact]
    public Task The_worked_example_with_marking_and_reopening() => WithDataAsync(async x =>
    {
        var due = new DateOnly(2027, 1, 16);
        var id = (await x.StartAsync(due)).Id;
        (await x.AddAsync(id, 1, 20, "2027-01-04")).Status.ShouldBe(LibraryStatus.Ok);
        (await x.AddAsync(id, 21, 50, "2027-01-06")).Status.ShouldBe(LibraryStatus.Ok);
        var added = (await x.AddAsync(id, 41, 60, "2027-01-07")).Response!;

        foreach (var reading in new[] { added, await x.GetAsync(id) })
        {
            var n = reading.Numbers;
            (n.PagesTotal, n.PagesRead, n.PagesRemaining, n.ReadingDays, n.NoForecast).ShouldBe((300, 60, 240, 3, null));
            n.PerCalendarDay.ShouldBe(new ReadingSpeedResponse(15, new DateOnly(2027, 1, 23)));
            n.PerReadingDay.ShouldBe(new ReadingSpeedResponse(20, new DateOnly(2027, 1, 19)));
            n.Due.ShouldBe(new ReadingDueResponse(due, 25, 10, 0));
            reading.Entries!.Select(e => (e.ReadOn!.Value.Day, e.NewPages)).ShouldBe([(7, 10), (6, 30), (4, 20)]);
            reading.NextPage.ShouldBe(61);
        }

        var listed = (await x.Service.ListAsync(x.UserA, new ListReadingsRequest { TimeZone = Zone }, Ct)).Response!.Readings.Single();
        listed.Numbers.Due!.PagesPerDay.ShouldBe(25);

        var finished = await x.StateAsync(id, "finished", due);
        (finished.Numbers.PagesRead, finished.Numbers.PagesRemaining, finished.Numbers.Due, finished.NextPage).ShouldBe((300, 0, null, null));
        finished.Entries!.Select(e => e.NewPages).ShouldBe([10, 30, 20]);
        (await x.AddAsync(id, 61, 70, "2027-01-07")).Problem!.Code.ShouldBe(LibraryErrorCodes.ReadingClosed);
        (await x.RemoveAsync(id, finished.Entries![0].Id)).Status.ShouldBe(LibraryStatus.Conflict);
        (await x.ReplaceAsync(id, finished.Entries![0].Id, 1, 2, null)).Status.ShouldBe(LibraryStatus.Conflict);

        var reopened = await x.StateAsync(id, "open", due);
        (reopened.Numbers.PagesRead, reopened.Numbers.PagesRemaining, reopened.NextPage).ShouldBe((60, 240, 61));
    });

    [Fact]
    public Task Entries_are_replaced_and_removed_and_wrong_ones_refused() => WithDataAsync(async x =>
    {
        var id = (await x.StartAsync()).Id;
        var first = (await x.AddAsync(id, 1, 10, null)).Response!.Entries!.Single();
        (first.Before, first.ReadOn, first.NewPages).ShouldBe((true, null, 10));

        var replaced = (await x.ReplaceAsync(id, first.Id, 5, 30, "2027-01-05")).Response!;
        replaced.Entries!.Single().ShouldBe(new ReadingEntryResponse(first.Id, new DateOnly(2027, 1, 5), null, 5, 30, 26));
        replaced.Numbers.PagesRead.ShouldBe(26);

        (await x.AddAsync(id, 290, 301, "2027-01-07")).Problem!.Code.ShouldBe(LibraryErrorCodes.Pages);
        (await x.AddAsync(id, 1, 2, "2027-01-08")).Problem!.Code.ShouldBe(LibraryErrorCodes.ReadOn);
        (await x.ReplaceAsync(id, first.Id, 1, 2, "2027-01-08")).Problem!.Code.ShouldBe(LibraryErrorCodes.ReadOn);
        (await x.ReplaceAsync(id, int.MaxValue, 1, 2, null)).Status.ShouldBe(LibraryStatus.NotFound);
        (await x.RemoveAsync(id, int.MaxValue)).Status.ShouldBe(LibraryStatus.NotFound);

        // An entry of another reading cannot be reached through an own one.
        var other = await x.Service.CreateAsync(x.UserB, new CreateReadingRequest { BookId = x.BookId, TimeZone = Zone }, Ct);
        var foreign = (await x.AddAsync(other.Response!.Id, 1, 2, null, x.UserB)).Response!.Entries!.Single().Id;
        (await x.ReplaceAsync(id, foreign, 1, 2, null)).Status.ShouldBe(LibraryStatus.NotFound);
        (await x.RemoveAsync(id, foreign)).Status.ShouldBe(LibraryStatus.NotFound);

        var removed = (await x.RemoveAsync(id, first.Id)).Response!;
        removed.Entries!.ShouldBeEmpty();
        (removed.Numbers.PagesRead, removed.NextPage).ShouldBe((0, 1));
    });

    [Fact]
    public Task Somebody_elses_reading_is_not_found() => WithDataAsync(async x =>
    {
        var id = (await x.StartAsync()).Id;
        var entry = (await x.AddAsync(id, 1, 10, null)).Response!.Entries!.Single().Id;

        (await x.AddAsync(id, 1, 2, null, x.UserB)).Status.ShouldBe(LibraryStatus.NotFound);
        (await x.ReplaceAsync(id, entry, 1, 2, null, x.UserB)).Status.ShouldBe(LibraryStatus.NotFound);
        (await x.RemoveAsync(id, entry, x.UserB)).Status.ShouldBe(LibraryStatus.NotFound);
        (await x.Service.GetAsync(x.UserB, new GetReadingRequest { Id = id, TimeZone = Zone }, Ct)).Status.ShouldBe(LibraryStatus.NotFound);
        (await x.GetAsync(id)).Numbers.PagesRead.ShouldBe(10);
    });

    [Fact]
    public Task Today_is_the_day_of_the_callers_zone() => WithDataAsync(async x =>
    {
        // Already the 8th in Berlin, still the 7th in New York.
        x.Clock.Now = new DateTimeOffset(2027, 1, 7, 23, 30, 0, TimeSpan.Zero);
        var id = (await x.StartAsync()).Id;

        (await x.AddAsync(id, 1, 10, "2027-01-08", zone: "America/New_York")).Problem!.Code.ShouldBe(LibraryErrorCodes.ReadOn);
        (await x.AddAsync(id, 1, 10, "2027-01-08")).Status.ShouldBe(LibraryStatus.Ok);

        (await x.GetAsync(id)).Numbers.ReadingDays.ShouldBe(1);
        // Seen from New York the entry lies ahead: read, but not yet part of the speed.
        var behind = (await x.GetAsync(id, "America/New_York")).Numbers;
        (behind.PagesRead, behind.ReadingDays, behind.NoForecast).ShouldBe((10, 0, "noRecentReading"));
    });
}
