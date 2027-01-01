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
/// Roadmap 0047.7 against a real Postgres (migration 0092): <see cref="StudyGoalRepository"/>. One rolled-back transaction per test; only the test with
/// two connections commits and removes its rows again. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class StudyGoalDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Zone = "Europe/Berlin";

    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 1, 1);
    private static readonly DateOnly Due = Today.AddDays(29);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Ctx(IDbConnection C, IDbTransaction T, int UserA, int UserB, int AuthorId, int First, int Second)
    {
        public Task<StudyGoalWrite> CreateAsync(params int[] books) => CreateAsync(Due, books);

        public Task<StudyGoalWrite> CreateAsync(DateOnly due, params int[] books) =>
            StudyGoalRepository.CreateAsync(C, T, UserA, new StudyGoalData("Goal", due, "open", books), Zone, Now, Ct);

        public Task<StudyGoalWrite> ChangeAsync(int id, int[] books, string state = "open", string name = "Goal", int? userId = null) =>
            StudyGoalRepository.UpdateAsync(C, T, userId ?? UserA, id, new StudyGoalData(name, Due, state, books), Zone, Now, Ct);

        public Task<StoredStudyGoal?> GetAsync(int id, int? userId = null) => StudyGoalRepository.GetAsync(C, T, userId ?? UserA, id, Ct);

        public async Task<int> StartAsync(int bookId, string state = "open", DateOnly? due = null) =>
            (await ReadingRepository.CreateAsync(C, T, UserA, new NewReading(bookId, null, null, due, state), Zone, Now, Ct)).Reading!.Id;

        public Task GiveUpAsync(StoredReading reading) => ReadingRepository.UpdateAsync(C, T, UserA, reading.Id,
            new ReadingChange(new PageRange(reading.FromPage, reading.ToPage), reading.DueDate, ReadingStates.Abandoned), Zone, Now, Ct);

        public Task<int> ReadingCountAsync() => C.ExecuteScalarAsync<int>(
            """SELECT count(*)::int4 FROM "unshackled-word"."BookReadings" WHERE "UserId" = @UserA""", new { UserA }, T);
    }

    private static Task<int> NewUserAsync(IDbConnection connection, IDbTransaction? transaction, string tag) => connection.QuerySingleAsync<int>("""
        INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
        VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
        RETURNING "Id"
        """, new { Name = "goal-" + tag + "-" + Guid.NewGuid().ToString("N") }, transaction);

    private static BookData Book(string title, int authorId, int pages) => new(title, null, [authorId], null, 1, pages, null, null, null, []);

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
        var caller = new LibraryCaller(a, false);
        var author = (await LibraryRepository.CreateAuthorAsync(connection, transaction, caller,
            new AuthorData("Owen" + Guid.NewGuid().ToString("N")[..12], "John", null), Ct)).Entry!.Id;
        var first = (await LibraryRepository.CreateBookAsync(connection, transaction, caller, Book("Alpha", author, 100), Ct)).Entry!.Id;
        var second = (await LibraryRepository.CreateBookAsync(connection, transaction, caller, Book("Beta", author, 200), Ct)).Entry!.Id;

        await test(new Ctx(connection, transaction, a, b, author, first, second));

        await transaction.RollbackAsync(Ct);
    }

    [Fact]
    public Task The_daily_number_follows_the_books_that_are_not_given_up() => WithTransactionAsync(async x =>
    {
        var goal = (await x.CreateAsync(x.First, x.Second)).Goal!;

        var response = StudyGoalNumbers.Response(goal, Today);
        (response.Numbers.PagesTotal, response.Numbers.Due!.PagesPerDay).ShouldBe((300, 10));
        response.Readings.Select(r => (r.Book.Title, r.Book.Authors.Single().FirstName, r.State, r.PagesTotal))
            .ShouldBe([("Alpha", "John", "open", 100), ("Beta", "John", "open", 200)]);
        goal.CreatedAt.Offset.ShouldBe(TimeSpan.Zero);

        await x.GiveUpAsync(goal.Readings[1]);

        var after = StudyGoalNumbers.Response((await x.GetAsync(goal.Id))!, Today);
        (after.Numbers.PagesTotal, after.Numbers.Due!.PagesPerDay).ShouldBe((100, 4));
    });

    [Fact]
    public Task A_finished_book_counts_as_read_and_a_given_up_one_starts_anew() => WithTransactionAsync(async x =>
    {
        var finished = await x.StartAsync(x.First, "finished");
        var givenUp = await x.StartAsync(x.Second);
        await x.GiveUpAsync((await ReadingRepository.GetAsync(x.C, x.T, x.UserA, givenUp, Ct))!);

        var goal = (await x.CreateAsync(x.First, x.Second)).Goal!;

        goal.Readings[0].Id.ShouldBe(finished);
        (goal.Readings[1].State, goal.Readings[1].Id == givenUp).ShouldBe(("open", false));
        var response = StudyGoalNumbers.Response(goal, Today);
        (response.Numbers.PagesRead, response.Numbers.PagesRemaining).ShouldBe((100, 200));
        (await x.ReadingCountAsync()).ShouldBe(3);
    });

    [Fact]
    public Task A_second_goal_shares_the_open_reading_and_a_day_counts_once() => WithTransactionAsync(async x =>
    {
        var open = await x.StartAsync(x.First, due: Due.AddDays(1));
        var one = (await x.CreateAsync(x.First, x.Second)).Goal!;
        var two = (await x.CreateAsync(x.First)).Goal!;

        two.Readings.Single().Id.ShouldBe(open);
        (await x.ReadingCountAsync()).ShouldBe(2);
        foreach (var reading in one.Readings)
        {
            await ReadingRepository.AddEntryAsync(x.C, x.T, x.UserA, reading.Id, new ReadingEntryData(Today, new PageRange(1, 10)), Zone, Now, Ct);
        }

        var response = StudyGoalNumbers.Response((await x.GetAsync(one.Id))!, Today);
        (response.Numbers.PagesRead, response.Numbers.ReadingDays, response.Numbers.Due!.Today).ShouldBe((20, 1, 20));
        response.Readings.Select(r => r.DueAfterGoal).ShouldBe([true, false]);
    });

    [Fact]
    public Task Books_are_kept_added_and_removed_without_touching_readings() => WithTransactionAsync(async x =>
    {
        var goal = (await x.CreateAsync(x.First)).Goal!;
        var kept = goal.Readings.Single().Id;

        var both = await x.ChangeAsync(goal.Id, [x.Second, x.First], name: "Renamed");
        (both.Status, both.Goal!.Name, both.Goal.Readings.Count).ShouldBe((StudyGoalWriteStatus.Ok, "Renamed", 2));
        both.Goal.Readings[0].Id.ShouldBe(kept);

        var one = await x.ChangeAsync(goal.Id, [x.Second]);
        one.Goal!.Readings.Single().Book.Id.ShouldBe(x.Second);
        (await ReadingRepository.GetAsync(x.C, x.T, x.UserA, kept, Ct))!.State.ShouldBe("open");

        (await x.ChangeAsync(goal.Id, [x.First])).Goal!.Readings.Single().Id.ShouldBe(kept);
        (await x.ReadingCountAsync()).ShouldBe(2);
    });

    [Fact]
    public Task A_book_that_stays_keeps_both_readings_after_a_merge() => WithTransactionAsync(async x =>
    {
        var goal = (await x.CreateAsync(x.First, x.Second)).Goal!;
        // As a merge of the second book into the first leaves it for a reader with one of them closed.
        await x.C.ExecuteAsync("""
            UPDATE "unshackled-word"."BookReadings" SET "State" = 'finished' WHERE "Id" = @Moved;
            UPDATE "unshackled-word"."BookReadings" SET "BookId" = @First WHERE "Id" = @Moved;
            """, new { Moved = goal.Readings[1].Id, x.First }, x.T);

        var write = await x.ChangeAsync(goal.Id, [x.First], name: "Renamed");

        write.Goal!.Readings.Count.ShouldBe(2);
    });

    [Fact]
    public Task Of_a_closed_goal_only_the_state_changes() => WithTransactionAsync(async x =>
    {
        var goal = (await x.CreateAsync(x.First)).Goal!;

        (await x.ChangeAsync(goal.Id, [x.First], "finished")).Status.ShouldBe(StudyGoalWriteStatus.Ok);
        (await x.ChangeAsync(goal.Id, [x.First], "finished", "Renamed")).Status.ShouldBe(StudyGoalWriteStatus.Closed);
        (await x.ChangeAsync(goal.Id, [x.First, x.Second], "open")).Status.ShouldBe(StudyGoalWriteStatus.Closed);
        (await x.ChangeAsync(goal.Id, [x.First], "abandoned")).Goal!.State.ShouldBe("abandoned");
        (await x.ChangeAsync(goal.Id, [x.First], "finished")).Goal!.State.ShouldBe("finished");
        var open = (await x.ChangeAsync(goal.Id, [x.First])).Goal!;

        (open.State, open.Readings.Single().State).ShouldBe(("open", "open"));
        (await x.ReadingCountAsync()).ShouldBe(1);
    });

    [Fact]
    public Task A_goal_without_readings_is_empty_and_can_be_filled_again() => WithTransactionAsync(async x =>
    {
        var goal = (await x.CreateAsync(x.First)).Goal!;
        await ReadingRepository.DeleteAsync(x.C, x.T, x.UserA, goal.Readings.Single().Id, Ct);

        var empty = StudyGoalNumbers.Response((await x.GetAsync(goal.Id))!, Today);
        (empty.Numbers.PagesTotal, empty.Numbers.PagesRead, empty.Numbers.PagesRemaining, empty.Readings.Count).ShouldBe((0, 0, 0, 0));

        (await x.ChangeAsync(goal.Id, [])).Status.ShouldBe(StudyGoalWriteStatus.Ok);
        (await x.ChangeAsync(goal.Id, [x.First])).Goal!.Readings.Count.ShouldBe(1);
        // With a book in it, the last one cannot be taken out.
        (await x.ChangeAsync(goal.Id, [])).Status.ShouldBe(StudyGoalWriteStatus.NoBooks);

        await ReadingRepository.DeleteAsync(x.C, x.T, x.UserA, (await x.GetAsync(goal.Id))!.Readings.Single().Id, Ct);
        (await x.ChangeAsync(goal.Id, [], "finished")).Goal!.State.ShouldBe("finished");
    });

    [Fact]
    public Task An_emptied_closed_goal_can_still_be_reopened() => WithTransactionAsync(async x =>
    {
        var goal = (await x.CreateAsync(x.First)).Goal!;
        await x.ChangeAsync(goal.Id, [x.First], "finished");
        await ReadingRepository.DeleteAsync(x.C, x.T, x.UserA, goal.Readings.Single().Id, Ct);

        var write = await x.ChangeAsync(goal.Id, []);

        (write.Status, write.Goal!.State).ShouldBe((StudyGoalWriteStatus.Ok, "open"));
    });

    [Fact]
    public Task Somebody_elses_goal_is_not_found_and_an_unknown_book_is_refused() => WithTransactionAsync(async x =>
    {
        var goal = (await x.CreateAsync(x.First)).Goal!;

        (await x.GetAsync(goal.Id, x.UserB)).ShouldBeNull();
        (await StudyGoalRepository.ListAsync(x.C, x.T, x.UserB, null, Ct)).ShouldBeEmpty();
        (await x.ChangeAsync(goal.Id, [x.First], userId: x.UserB)).Status.ShouldBe(StudyGoalWriteStatus.NotFound);
        (await StudyGoalRepository.DeleteAsync(x.C, x.T, x.UserB, goal.Id, Ct)).ShouldBeFalse();
        (await x.CreateAsync(x.First, int.MaxValue)).Status.ShouldBe(StudyGoalWriteStatus.UnknownBook);

        (await StudyGoalRepository.DeleteAsync(x.C, x.T, x.UserA, goal.Id, Ct)).ShouldBeTrue();
        (await x.GetAsync(goal.Id)).ShouldBeNull();
        (await x.ReadingCountAsync()).ShouldBe(1);
    });

    [Fact]
    public Task The_list_has_open_goals_by_due_date_then_the_others_newest_first() => WithTransactionAsync(async x =>
    {
        var later = (await x.CreateAsync(Due.AddDays(5), x.First)).Goal!.Id;
        var oldClosed = (await x.CreateAsync(x.First)).Goal!.Id;
        var sooner = (await x.CreateAsync(Due, x.First)).Goal!.Id;
        var newClosed = (await x.CreateAsync(x.First)).Goal!.Id;
        await x.ChangeAsync(oldClosed, [x.First], "finished");
        await x.ChangeAsync(newClosed, [x.First], "abandoned");

        (await StudyGoalRepository.ListAsync(x.C, x.T, x.UserA, null, Ct)).Select(g => g.Id).ShouldBe([sooner, later, newClosed, oldClosed]);
        (await StudyGoalRepository.ListAsync(x.C, x.T, x.UserA, "finished", Ct)).Single().Id.ShouldBe(oldClosed);
    });

    /// <summary>Through the service with real repositories: a second goal started meanwhile, and the reader's time zone.</summary>
    [Fact]
    public async Task A_reading_started_meanwhile_is_used_and_today_follows_the_time_zone()
    {
        var connectionString = ConnectionString();
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var opened = new NpgsqlConnection(connectionString);
            await opened.OpenAsync(Ct);
            return (IDbConnection)opened;
        });
        var repository = new StudyGoalRepository(factory);
        var library = new LibraryRepository(factory, new AdminLogRepository(null!));

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        var userId = await NewUserAsync(connection, null, "c");
        var caller = new LibraryCaller(userId, false);

        try
        {
            var tag = Guid.NewGuid().ToString("N")[..12];
            var author = (await library.CreateAuthorAsync(caller, new AuthorData("Race" + tag, null, null), Ct)).Entry!.Id;
            var bookId = (await library.CreateBookAsync(caller, Book("Race " + tag, author, 300), Ct)).Entry!.Id;
            var data = new StudyGoalData("Race", Due, "open", [bookId]);

            StudyGoalWrite first;
            Task<StudyGoalWrite> second;
            await using (var transaction = await connection.BeginTransactionAsync(Ct))
            {
                first = await StudyGoalRepository.CreateAsync(connection, transaction, userId, data, Zone, Now, Ct);
                second = Task.Run(() => repository.CreateAsync(userId, data, Zone, Now, Ct), Ct);
                // Long enough for the second writer to find no reading and block on the unique index.
                await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
                second.IsCompleted.ShouldBeFalse();
                await transaction.CommitAsync(Ct);
            }

            var other = await second;
            other.Status.ShouldBe(StudyGoalWriteStatus.Ok);
            other.Goal!.Readings.Single().Id.ShouldBe(first.Goal!.Readings.Single().Id);

            // 23:30 UTC on 1 January is already the 2nd in Berlin: 29 days are left there, 30 in New York.
            var clock = Substitute.For<TimeProvider>();
            clock.GetUtcNow().Returns(new DateTimeOffset(2027, 1, 1, 23, 30, 0, TimeSpan.Zero));
            var service = new StudyGoalService(repository, new ReadingRepository(factory), new ActivityRepository(factory), clock);
            var berlin = await service.GetAsync(userId, new GetStudyGoalRequest { Id = other.Goal.Id, TimeZone = Zone }, Ct);
            var newYork = await service.GetAsync(userId, new GetStudyGoalRequest { Id = other.Goal.Id, TimeZone = "America/New_York" }, Ct);

            (berlin.Response!.Numbers.Due!.PagesPerDay, newYork.Response!.Numbers.Due!.PagesPerDay).ShouldBe((11, 10));
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."StudyGoals" WHERE "UserId" = @userId;
                DELETE FROM "unshackled-word"."BookReadings" WHERE "UserId" = @userId;
                DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @userId;
                DELETE FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = @userId;
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = @userId;
                """, new { userId });
        }
    }
}
