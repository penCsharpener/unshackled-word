using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Infrastructure.Books;
using UnshackledWord.Infrastructure.Repositories;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0047.4 against a real Postgres (migration 0092): <see cref="ReadingRepository"/>. One rolled-back transaction per test; only the
/// concurrency test commits and removes its rows again. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class ReadingRepositoryDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Zone = "Europe/Berlin";

    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Ctx(IDbConnection C, IDbTransaction T, int UserA, int UserB, int AuthorId, int BookId)
    {
        public IAdminLogRepository Log { get; } = new AdminLogRepository(null!);

        public Task<ReadingWrite> StartAsync(int? from = null, int? to = null, string state = "open", int? userId = null, int? bookId = null,
            DateOnly? due = null, string zone = Zone, DateTimeOffset? now = null) =>
            ReadingRepository.CreateAsync(C, T, userId ?? UserA, new NewReading(bookId ?? BookId, from, to, due, state), zone, now ?? Now, Ct);

        public Task<ReadingWrite> ChangeAsync(int id, int from, int to, string state, int? userId = null, DateOnly? due = null,
            DateTimeOffset? now = null) =>
            ReadingRepository.UpdateAsync(C, T, userId ?? UserA, id, new ReadingChange(new PageRange(from, to), due, state), Zone, now ?? Now, Ct);

        public Task<ReadingResponse?> GetAsync(int id, int? userId = null) => ReadingRepository.GetAsync(C, T, userId ?? UserA, id, Ct);

        public Task<BookReadingReference?> FindAsync(int? userId = null) => ReadingRepository.FindForBookAsync(C, T, userId ?? UserA, BookId, Ct);

        public async Task<int> BookAsync(string title, int lastPage = 336) =>
            (await LibraryRepository.CreateBookAsync(C, T, new LibraryCaller(UserA, false),
                new BookData(title, null, [AuthorId], null, 1, lastPage, null, null, null, []), Ct)).Entry!.Id;

        public Task<LibraryWrite<LibraryBook>> CorrectBookAsync(int lastPage) =>
            LibraryRepository.UpdateBookAsync(C, T, Log, BookId, new LibraryCaller(UserA, false),
                new BookData("Holiness", null, [AuthorId], null, 1, lastPage, null, null, null, []), Ct);
    }

    private static Task<int> NewUserAsync(IDbConnection connection, IDbTransaction? transaction, string tag) => connection.QuerySingleAsync<int>("""
        INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
        VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
        RETURNING "Id"
        """, new { Name = "reading-" + tag + "-" + Guid.NewGuid().ToString("N") }, transaction);

    private static string ConnectionString()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        return connectionString!;
    }

    private static async Task WithTransactionAsync(Func<Ctx, Task> test)
    {
        await using var connection = new NpgsqlConnection(ConnectionString());
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);

        var a = await NewUserAsync(connection, transaction, "a");
        var b = await NewUserAsync(connection, transaction, "b");
        var author = (await LibraryRepository.CreateAuthorAsync(connection, transaction, new LibraryCaller(a, false),
            new AuthorData("Ryle" + Guid.NewGuid().ToString("N")[..12], "J. C.", null), Ct)).Entry!.Id;
        var ctx = new Ctx(connection, transaction, a, b, author, 0);

        await test(ctx with { BookId = await ctx.BookAsync("Holiness") });

        await transaction.RollbackAsync(Ct);
    }

    [Fact]
    public Task A_reading_takes_the_books_range_and_can_be_narrowed() => WithTransactionAsync(async x =>
    {
        var due = new DateOnly(2027, 3, 31);
        var write = await x.StartAsync(to: 310, due: due);

        write.Status.ShouldBe(ReadingWriteStatus.Ok);
        var reading = (await x.GetAsync(write.Reading!.Id))!;
        (reading.State, reading.FromPage, reading.ToPage, reading.DueDate, reading.ClosedOn).ShouldBe(("open", 1, 310, (DateOnly?)due, null));
        (reading.Book.Id, reading.Book.Title, reading.Book.FirstPage, reading.Book.LastPage).ShouldBe((x.BookId, "Holiness", 1, 336));
        reading.Book.Authors.Single().FirstName.ShouldBe("J. C.");
        reading.CreatedAt.Offset.ShouldBe(TimeSpan.Zero);
        (await x.ChangeAsync(reading.Id, 1, 310, "open")).Reading!.DueDate.ShouldBeNull();
    });

    [Fact]
    public Task Starting_twice_is_refused_with_the_open_reading_and_each_user_has_an_own_one() => WithTransactionAsync(async x =>
    {
        var id = (await x.StartAsync()).Reading!.Id;

        var again = await x.StartAsync();
        (again.Status, again.OpenId).ShouldBe((ReadingWriteStatus.OpenExists, (int?)id));
        (await x.StartAsync(state: "finished")).Status.ShouldBe(ReadingWriteStatus.OpenExists);
        (await x.StartAsync(userId: x.UserB)).Status.ShouldBe(ReadingWriteStatus.Ok);
    });

    [Fact]
    public Task A_book_never_started_can_be_marked_as_read_and_then_be_started_again() => WithTransactionAsync(async x =>
    {
        var marked = (await x.StartAsync(state: "finished")).Reading!;

        (marked.State, marked.FromPage, marked.ToPage, marked.ClosedOn).ShouldBe(("finished", 1, 336, (DateOnly?)Today));
        (await x.FindAsync()).ShouldBe(new BookReadingReference(marked.Id, "finished"));

        var second = await x.StartAsync();
        second.Status.ShouldBe(ReadingWriteStatus.Ok);
        (await x.FindAsync()).ShouldBe(new BookReadingReference(second.Reading!.Id, "open"));
        (await x.FindAsync(x.UserB)).ShouldBeNull();
    });

    [Fact]
    public Task Marking_giving_up_and_reopening_set_and_clear_the_day() => WithTransactionAsync(async x =>
    {
        var first = (await x.StartAsync()).Reading!.Id;

        (await x.ChangeAsync(first, 1, 336, "finished")).Reading!.ClosedOn.ShouldBe(Today);
        (await x.ChangeAsync(first, 1, 336, "finished", now: Now.AddDays(5))).Reading!.ClosedOn.ShouldBe(Today);
        (await x.ChangeAsync(first, 1, 100, "finished")).Status.ShouldBe(ReadingWriteStatus.Closed);
        (await x.ChangeAsync(first, 1, 336, "open")).Reading!.ClosedOn.ShouldBeNull();
        (await x.ChangeAsync(first, 1, 336, "abandoned")).Reading!.ClosedOn.ShouldBe(Today);

        var second = (await x.StartAsync()).Reading!.Id;
        var refused = await x.ChangeAsync(first, 1, 336, "open");
        (refused.Status, refused.OpenId).ShouldBe((ReadingWriteStatus.OpenExists, (int?)second));
        (await x.GetAsync(first))!.State.ShouldBe("abandoned");
    });

    [Fact]
    public Task A_correction_of_the_book_leaves_a_started_reading_unchanged() => WithTransactionAsync(async x =>
    {
        var id = (await x.StartAsync()).Reading!.Id;
        (await x.CorrectBookAsync(300)).Status.ShouldBe(LibraryWriteStatus.Ok);

        var reading = (await x.GetAsync(id))!;
        (reading.FromPage, reading.ToPage, reading.Book.LastPage).ShouldBe((1, 336, 300));
        (await x.ChangeAsync(id, 5, 330, "open")).Status.ShouldBe(ReadingWriteStatus.Ok);
        (await x.ChangeAsync(id, 5, 331, "open")).Status.ShouldBe(ReadingWriteStatus.OutsideBook);
    });

    [Fact]
    public Task Pages_outside_the_book_and_unknown_books_are_refused() => WithTransactionAsync(async x =>
    {
        (await x.StartAsync(to: 337)).Status.ShouldBe(ReadingWriteStatus.OutsideBook);
        (await x.StartAsync(bookId: -1)).Status.ShouldBe(ReadingWriteStatus.UnknownBook);
        (await x.FindAsync()).ShouldBeNull();
    });

    [Fact]
    public Task A_foreign_reading_is_not_found_even_for_a_maintainer() => WithTransactionAsync(async x =>
    {
        var id = (await x.StartAsync()).Reading!.Id;

        // The repository takes no role: a maintainer is just another user here.
        (await x.GetAsync(id, x.UserB)).ShouldBeNull();
        (await x.ChangeAsync(id, 1, 336, "finished", userId: x.UserB)).Status.ShouldBe(ReadingWriteStatus.NotFound);
        (await ReadingRepository.DeleteAsync(x.C, x.T, x.UserB, id, Ct)).ShouldBeFalse();
        (await ReadingRepository.ListAsync(x.C, x.T, x.UserB, null, Ct)).ShouldBeEmpty();
        (await x.GetAsync(id))!.State.ShouldBe("open");
    });

    [Fact]
    public Task Deleting_removes_the_entries_and_frees_the_book() => WithTransactionAsync(async x =>
    {
        var id = (await x.StartAsync()).Reading!.Id;
        await x.C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."BookReadingEntries" ("ReadingId", "FromPage", "ToPage")
            VALUES (@id, 1, 10)
            """, new { id }, x.T);
        var owner = new LibraryCaller(x.UserA, false);
        (await LibraryRepository.DeleteBookAsync(x.C, x.T, x.Log, x.BookId, owner, Ct)).Status.ShouldBe(LibraryWriteStatus.InUse);

        (await ReadingRepository.DeleteAsync(x.C, x.T, x.UserA, id, Ct)).ShouldBeTrue();

        (await x.C.ExecuteScalarAsync<int>("""SELECT count(*)::int4 FROM "unshackled-word"."BookReadingEntries" WHERE "ReadingId" = @id""",
            new { id }, x.T)).ShouldBe(0);
        (await LibraryRepository.DeleteBookAsync(x.C, x.T, x.Log, x.BookId, owner, Ct)).Status.ShouldBe(LibraryWriteStatus.Ok);
    });

    [Fact]
    public Task Open_readings_come_by_latest_activity_then_closed_ones_by_their_day() => WithTransactionAsync(async x =>
    {
        var older = (await x.StartAsync()).Reading!.Id;
        var newer = (await x.StartAsync(bookId: await x.BookAsync("B"))).Reading!.Id;
        var closedEarlier = (await x.StartAsync(bookId: await x.BookAsync("C"), state: "finished", now: Now.AddDays(-3))).Reading!.Id;
        var closedLater = (await x.StartAsync(bookId: await x.BookAsync("D"), state: "finished")).Reading!.Id;
        await x.C.ExecuteAsync("""
            UPDATE "unshackled-word"."BookReadings" SET "CreatedAt" = now() - interval '2 days' WHERE "Id" = @older;
            UPDATE "unshackled-word"."BookReadings" SET "CreatedAt" = now() - interval '1 day' WHERE "Id" = @newer;
            """, new { older, newer }, x.T);

        async Task<List<int>> ListAsync(string? state) =>
            (await ReadingRepository.ListAsync(x.C, x.T, x.UserA, state, Ct)).Select(r => r.Id).ToList();

        (await ListAsync(null)).ShouldBe([newer, older, closedLater, closedEarlier]);
        (await ListAsync("finished")).ShouldBe([closedLater, closedEarlier]);
        (await ListAsync("abandoned")).ShouldBeEmpty();

        await x.C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."BookReadingEntries" ("ReadingId", "FromPage", "ToPage")
            VALUES (@older, 1, 10)
            """, new { older }, x.T);
        (await ListAsync("open")).ShouldBe([older, newer]);
    });

    [Theory]
    [InlineData("Europe/Berlin", 2)]
    [InlineData("America/New_York", 1)]
    [InlineData("Asia/Calcutta", 2)]
    public Task The_day_of_closing_is_the_readers(string zone, int day) => WithTransactionAsync(async x =>
    {
        var lateEvening = new DateTimeOffset(2027, 1, 1, 23, 30, 0, TimeSpan.Zero);

        var reading = (await x.StartAsync(state: "finished", zone: zone, now: lateEvening)).Reading!;

        reading.ClosedOn.ShouldBe(new DateOnly(2027, 1, day));
    });

    /// <summary>A second request passes the check while the first has not committed yet; the partial unique index must end in the same answer.</summary>
    [Fact]
    public async Task Concurrent_starts_and_reopenings_end_in_the_conflict()
    {
        var connectionString = ConnectionString();
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var opened = new NpgsqlConnection(connectionString);
            await opened.OpenAsync(Ct);
            return (IDbConnection)opened;
        });
        var repository = new ReadingRepository(factory);
        var library = new LibraryRepository(factory, new AdminLogRepository(null!));

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        var userId = await NewUserAsync(connection, null, "c");
        var caller = new LibraryCaller(userId, false);

        try
        {
            var tag = Guid.NewGuid().ToString("N")[..12];
            var author = (await library.CreateAuthorAsync(caller, new AuthorData("Race" + tag, null, null), Ct)).Entry!.Id;
            var bookId = (await library.CreateBookAsync(caller,
                new BookData("Race " + tag, null, [author], null, 1, 10, null, null, null, []), Ct)).Entry!.Id;
            var reading = new NewReading(bookId, null, null, null, ReadingStates.Open);

            var start = await RaceAsync(connection, t => ReadingRepository.CreateAsync(connection, t, userId, reading, Zone, Now, Ct),
                () => repository.CreateAsync(userId, reading, Zone, Now, Ct));
            (start.Second.Status, start.Second.OpenId).ShouldBe((ReadingWriteStatus.OpenExists, (int?)start.First.Reading!.Id));

            // Reopening the first while a second one is being started.
            var closed = start.First.Reading.Id;
            var finish = new ReadingChange(new PageRange(1, 10), null, ReadingStates.Finished);
            await repository.UpdateAsync(userId, closed, finish, Zone, Now, Ct);
            var reopen = await RaceAsync(connection, t => ReadingRepository.CreateAsync(connection, t, userId, reading, Zone, Now, Ct),
                () => repository.UpdateAsync(userId, closed, finish with { State = ReadingStates.Open }, Zone, Now, Ct));
            (reopen.Second.Status, reopen.Second.OpenId).ShouldBe((ReadingWriteStatus.OpenExists, (int?)reopen.First.Reading!.Id));
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."BookReadings" WHERE "UserId" = @userId;
                DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @userId;
                DELETE FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = @userId;
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = @userId;
                """, new { userId });
        }
    }

    private static async Task<(T First, T Second)> RaceAsync<T>(NpgsqlConnection connection, Func<IDbTransaction, Task<T>> first, Func<Task<T>> second)
    {
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        var written = await first(transaction);
        var waiting = Task.Run(second, Ct);
        // Long enough for the second writer to pass its check and block on the unique index.
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        waiting.IsCompleted.ShouldBeFalse();
        await transaction.CommitAsync(Ct);

        return (written, await waiting);
    }
}
