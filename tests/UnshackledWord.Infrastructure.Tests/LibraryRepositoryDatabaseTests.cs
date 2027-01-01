using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Infrastructure.Books;
using UnshackledWord.Infrastructure.Repositories;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0047.2 against a real Postgres (migration 0092): <see cref="LibraryRepository"/>. One rolled-back transaction per test, fresh users and
/// unique names; only the concurrency test commits and removes its rows again. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class LibraryRepositoryDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Isbn10 = "3-16-148410-X";
    private const string Isbn1 = "9783161484100";
    private const string Isbn2 = "9780306406157";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Ctx(IDbConnection C, IDbTransaction T, LibraryCaller UserA, LibraryCaller UserB, LibraryCaller Maintainer, string Tag)
    {
        public IAdminLogRepository Log { get; } = new AdminLogRepository(null!);

        public async Task<int> AuthorAsync(string lastName, string? firstName = null, LibraryCaller? caller = null) =>
            (await LibraryRepository.CreateAuthorAsync(C, T, caller ?? UserA, new AuthorData(lastName, firstName, null), Ct)).Entry!.Id;

        public BookData Book(string title, int[] authors, int? publisherId = null, params string[] isbns) =>
            new(title, null, authors, publisherId, 1, 336, null, null, null, isbns);

        public Task<LibraryWrite<LibraryBook>> CreateAsync(BookData data, LibraryCaller? caller = null) =>
            LibraryRepository.CreateBookAsync(C, T, caller ?? UserA, data, Ct);

        public Task<LibraryWrite<LibraryBook>> UpdateAsync(int id, LibraryCaller caller, BookData data) =>
            LibraryRepository.UpdateBookAsync(C, T, Log, id, caller, data, Ct);

        public Task<LibraryWrite<LibraryBook>> DeleteAsync(int id, LibraryCaller caller) =>
            LibraryRepository.DeleteBookAsync(C, T, Log, id, caller, Ct);

        public async Task<List<int>> SearchAsync(string query) =>
            (await LibraryRepository.ListBooksAsync(C, T, query, 1, Ct)).Books.Select(b => b.Id).ToList();

        public async Task<List<(string Action, int? Target, string Details)>> LogAsync(LibraryCaller actor) => (await C.QueryAsync<(string, int?, string)>(
            """SELECT "Action", "TargetUserId", "Details"::text FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @UserId ORDER BY "Id" """,
            new { actor.UserId }, T)).ToList();
    }

    private static Task<int> NewUserAsync(IDbConnection connection, IDbTransaction? transaction, string tag) => connection.QuerySingleAsync<int>("""
        INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
        VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
        RETURNING "Id"
        """, new { Name = "library-" + tag + "-" + Guid.NewGuid().ToString("N") }, transaction);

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

        // The ISBNs of the tests may exist in a filled database.
        await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."LibraryBookIsbns" WHERE "Isbn13" = ANY(@Isbns)""",
            new { Isbns = new[] { Isbn1, Isbn2 } }, transaction);

        var tag = Guid.NewGuid().ToString("N")[..12];
        await test(new Ctx(connection, transaction,
            new LibraryCaller(await NewUserAsync(connection, transaction, "a"), false),
            new LibraryCaller(await NewUserAsync(connection, transaction, "b"), false),
            new LibraryCaller(await NewUserAsync(connection, transaction, "m"), true), tag));

        await transaction.RollbackAsync(Ct);
    }

    [Fact]
    public Task A_book_of_user_A_is_found_by_user_B_who_cannot_change_it_a_maintainer_can() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Newton" + x.Tag, "John");
        var id = (await x.CreateAsync(x.Book("Olney Hymns", [author], null, Isbn1))).Entry!.Id;

        (await x.SearchAsync("newton" + x.Tag)).ShouldBe([id]);
        (await x.SearchAsync($"John Newton{x.Tag}")).ShouldBe([id]);
        (await x.SearchAsync($"Newton{x.Tag}, John")).ShouldBe([id]);
        (await x.SearchAsync(Isbn10)).ShouldBe([id]);
        (await x.SearchAsync("978-3-16-1484")).ShouldContain(id);
        (await LibraryRepository.GetBookByIsbnAsync(x.C, x.T, Isbn1, Ct))!.Id.ShouldBe(id);

        var changed = x.Book("Olney Hymns, 2nd", [author], null, Isbn1);
        (await x.UpdateAsync(id, x.UserB, changed)).Status.ShouldBe(LibraryWriteStatus.Forbidden);
        (await x.DeleteAsync(id, x.UserB)).Status.ShouldBe(LibraryWriteStatus.Forbidden);
        (await x.UpdateAsync(id, x.Maintainer, changed)).Entry!.Data.Title.ShouldBe("Olney Hymns, 2nd");
        (await x.UpdateAsync(-1, x.UserB, changed)).Status.ShouldBe(LibraryWriteStatus.NotFound);
    });

    [Fact]
    public Task The_author_order_is_kept_and_can_be_changed() => WithTransactionAsync(async x =>
    {
        var first = await x.AuthorAsync("Cowper" + x.Tag);
        var second = await x.AuthorAsync("Newton" + x.Tag);
        var publisher = (await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserA, new PublisherData("Oliver " + x.Tag, "London"), Ct)).Entry!;

        var book = (await x.CreateAsync(new BookData("Olney Hymns", "In three books", [second, first], publisher.Id, 3, 300, 1779, "1st", "Hymns.",
            [Isbn2, Isbn1]))).Entry!;

        book.Authors.Select(a => a.Id).ShouldBe([second, first]);
        book.Publisher.ShouldBe(new LibraryPublisherName(publisher.Id, "Oliver " + x.Tag, "London"));
        book.Data.Isbns.ShouldBe([Isbn2, Isbn1]);
        (book.Data.Subtitle, book.Data.Year, book.Data.Edition, book.Data.Description).ShouldBe(("In three books", 1779, "1st", "Hymns."));
        (await x.SearchAsync("Oliver " + x.Tag)).ShouldBe([book.Id]);

        var updated = (await x.UpdateAsync(book.Id, x.UserA, x.Book("Olney Hymns", [first, second]))).Entry!;

        updated.Authors.Select(a => a.Id).ShouldBe([first, second]);
        updated.Publisher.ShouldBeNull();
        updated.Data.Isbns.ShouldBeEmpty();
        (await x.LogAsync(x.UserA)).ShouldBeEmpty();
    });

    [Fact]
    public Task Wildcards_in_the_search_are_plain_characters() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Owen" + x.Tag);
        var percent = (await x.CreateAsync(x.Book($"100% {x.Tag}", [author]))).Entry!.Id;
        var underscore = (await x.CreateAsync(x.Book($"a_b\\c {x.Tag}", [author]))).Entry!.Id;
        await x.CreateAsync(x.Book($"1000 axbyc {x.Tag}", [author]));

        (await x.SearchAsync($"100% {x.Tag}")).ShouldBe([percent]);
        (await x.SearchAsync($"a_b\\c {x.Tag}")).ShouldBe([underscore]);
        var all = await LibraryRepository.ListBooksAsync(x.C, x.T, "%", 1, Ct);
        all.Books.ShouldAllBe(b => b.Data.Title.Contains('%'));
        all.Books.Select(b => b.Id).ShouldNotContain(underscore);
    });

    [Fact]
    public Task The_list_has_50_books_per_page_and_the_total() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Baxter" + x.Tag);
        for (var i = 0; i < 51; i++) await x.CreateAsync(x.Book($"{x.Tag} {i:00}", [author]));

        var first = await LibraryRepository.ListBooksAsync(x.C, x.T, x.Tag, 1, Ct);
        var second = await LibraryRepository.ListBooksAsync(x.C, x.T, x.Tag, 2, Ct);
        var third = await LibraryRepository.ListBooksAsync(x.C, x.T, x.Tag, 3, Ct);

        (first.Books.Count, first.Total).ShouldBe((50, 51));
        second.Books.Single().Data.Title.ShouldBe($"{x.Tag} 50");
        (third.Books.Count, third.Total).ShouldBe((0, 51));
    });

    [Fact]
    public Task A_used_isbn_or_an_unknown_entry_is_refused() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Bunyan" + x.Tag);
        var id = (await x.CreateAsync(x.Book("Pilgrim " + x.Tag, [author], null, Isbn1))).Entry!.Id;

        var refused = await x.CreateAsync(x.Book("Copy", [author], null, Isbn2, Isbn1), x.UserB);
        refused.Status.ShouldBe(LibraryWriteStatus.IsbnInUse);
        refused.Conflict.ShouldBe(new LibraryIsbnConflict(Isbn1, id, "Pilgrim " + x.Tag));
        (await x.SearchAsync("Copy")).ShouldNotContain(id);

        var other = (await x.CreateAsync(x.Book("Other " + x.Tag, [author]))).Entry!.Id;
        (await x.UpdateAsync(other, x.UserA, x.Book("Other", [author], null, Isbn1))).Status.ShouldBe(LibraryWriteStatus.IsbnInUse);
        (await x.UpdateAsync(id, x.UserA, x.Book("Pilgrim", [author], null, Isbn1))).Status.ShouldBe(LibraryWriteStatus.Ok);
        (await x.CreateAsync(x.Book("Nobody", [-1]))).Status.ShouldBe(LibraryWriteStatus.UnknownAuthor);
        (await x.CreateAsync(x.Book("Nowhere", [author], -1))).Status.ShouldBe(LibraryWriteStatus.UnknownPublisher);
    });

    [Fact]
    public Task An_existing_name_is_refused_with_its_id() => WithTransactionAsync(async x =>
    {
        var owen = await x.AuthorAsync("Owen" + x.Tag, "John");
        var other = await x.AuthorAsync("Other" + x.Tag);
        var banner = (await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserA, new PublisherData("Banner " + x.Tag, null), Ct)).Entry!.Id;
        var second = (await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserA, new PublisherData("Second " + x.Tag, null), Ct)).Entry!.Id;

        var again = await LibraryRepository.CreateAuthorAsync(x.C, x.T, x.UserB, new AuthorData("OWEN" + x.Tag, "john", null), Ct);
        (again.Status, again.ExistingId).ShouldBe((LibraryWriteStatus.NameExists, (int?)owen));
        var renamed = await LibraryRepository.UpdateAuthorAsync(x.C, x.T, x.Log, other, x.UserA, new AuthorData("Owen" + x.Tag, "John", null), Ct);
        (renamed.Status, renamed.ExistingId).ShouldBe((LibraryWriteStatus.NameExists, (int?)owen));
        // A note tells two people of the same name apart.
        (await LibraryRepository.CreateAuthorAsync(x.C, x.T, x.UserB, new AuthorData("Owen" + x.Tag, "John", "1616-1683"), Ct)).Status
            .ShouldBe(LibraryWriteStatus.Ok);

        var publisher = await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserB, new PublisherData("banner " + x.Tag, "Edinburgh"), Ct);
        (publisher.Status, publisher.ExistingId).ShouldBe((LibraryWriteStatus.NameExists, (int?)banner));
        (await LibraryRepository.UpdatePublisherAsync(x.C, x.T, x.Log, second, x.UserA, new PublisherData("Banner " + x.Tag, null), Ct)).ExistingId
            .ShouldBe(banner);
        // Its own name in another case is no conflict.
        (await LibraryRepository.UpdatePublisherAsync(x.C, x.T, x.Log, banner, x.UserA, new PublisherData("BANNER " + x.Tag, null), Ct)).Status
            .ShouldBe(LibraryWriteStatus.Ok);
    });

    [Fact]
    public Task Names_that_start_with_the_query_come_before_the_limit() => WithTransactionAsync(async x =>
    {
        for (var i = 0; i < LibraryRules.MaxNameHits; i++)
        {
            await x.AuthorAsync($"A{i:00} {x.Tag}");
            await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserA, new PublisherData($"A{i:00} {x.Tag}", null), Ct);
        }

        var author = await x.AuthorAsync(x.Tag + " Owen");
        var publisher = (await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserA, new PublisherData(x.Tag + " Trust", null), Ct)).Entry!.Id;

        (await LibraryRepository.ListAuthorsAsync(x.C, x.T, x.Tag, Ct))[0].Id.ShouldBe(author);
        (await LibraryRepository.ListPublishersAsync(x.C, x.T, x.Tag, Ct))[0].Id.ShouldBe(publisher);
    });

    [Fact]
    public Task An_entry_in_use_cannot_be_deleted() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Ryle" + x.Tag);
        var publisher = (await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserA, new PublisherData("Hunt " + x.Tag, null), Ct)).Entry!.Id;
        var id = (await x.CreateAsync(x.Book("Holiness " + x.Tag, [author], publisher, Isbn1))).Entry!.Id;

        (await LibraryRepository.DeleteAuthorAsync(x.C, x.T, x.Log, author, x.UserA, Ct)).Status.ShouldBe(LibraryWriteStatus.InUse);
        (await LibraryRepository.DeletePublisherAsync(x.C, x.T, x.Log, publisher, x.UserA, Ct)).Status.ShouldBe(LibraryWriteStatus.InUse);
        (await LibraryRepository.ListAuthorsAsync(x.C, x.T, "Ryle" + x.Tag, Ct)).Single().BookCount.ShouldBe(1);
        (await LibraryRepository.ListPublishersAsync(x.C, x.T, "Hunt " + x.Tag, Ct)).Single().BookCount.ShouldBe(1);

        await x.C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."BookReadings" ("UserId", "BookId", "FromPage", "ToPage")
            VALUES (@UserId, @id, 1, 10)
            """, new { x.UserB.UserId, id }, x.T);
        (await x.DeleteAsync(id, x.UserA)).Status.ShouldBe(LibraryWriteStatus.InUse);

        await x.C.ExecuteAsync("""DELETE FROM "unshackled-word"."BookReadings" WHERE "BookId" = @id""", new { id }, x.T);
        (await x.DeleteAsync(id, x.UserA)).Status.ShouldBe(LibraryWriteStatus.Ok);
        (await LibraryRepository.GetBookByIsbnAsync(x.C, x.T, Isbn1, Ct)).ShouldBeNull();
        (await LibraryRepository.DeleteAuthorAsync(x.C, x.T, x.Log, author, x.UserB, Ct)).Status.ShouldBe(LibraryWriteStatus.Forbidden);
        (await LibraryRepository.DeleteAuthorAsync(x.C, x.T, x.Log, author, x.UserA, Ct)).Status.ShouldBe(LibraryWriteStatus.Ok);
        (await LibraryRepository.DeletePublisherAsync(x.C, x.T, x.Log, publisher, x.UserA, Ct)).Status.ShouldBe(LibraryWriteStatus.Ok);
    });

    [Fact]
    public Task A_maintainer_changing_somebody_elses_entry_is_logged_with_before_and_after() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Flavel" + x.Tag);
        var publisher = (await LibraryRepository.CreatePublisherAsync(x.C, x.T, x.UserA, new PublisherData("Press " + x.Tag, null), Ct)).Entry!.Id;
        var id = (await x.CreateAsync(x.Book("Old " + x.Tag, [author]))).Entry!.Id;
        var own = await x.AuthorAsync("Own" + x.Tag, caller: x.Maintainer);

        await x.UpdateAsync(id, x.Maintainer, x.Book("New " + x.Tag, [author]));
        await LibraryRepository.UpdateAuthorAsync(x.C, x.T, x.Log, author, x.Maintainer, new AuthorData("Flavel2" + x.Tag, null, null), Ct);
        await x.DeleteAsync(id, x.Maintainer);
        await LibraryRepository.DeleteAuthorAsync(x.C, x.T, x.Log, author, x.Maintainer, Ct);
        await LibraryRepository.DeletePublisherAsync(x.C, x.T, x.Log, publisher, x.Maintainer, Ct);
        await LibraryRepository.DeleteAuthorAsync(x.C, x.T, x.Log, own, x.Maintainer, Ct);

        var log = await x.LogAsync(x.Maintainer);

        log.Select(l => l.Action).ShouldBe([
            AdminLogActions.LibraryEntryUpdated, AdminLogActions.LibraryEntryUpdated, AdminLogActions.LibraryEntryDeleted,
            AdminLogActions.LibraryEntryDeleted, AdminLogActions.LibraryEntryDeleted,
        ]);
        log.ShouldAllBe(l => l.Target == x.UserA.UserId);
        log[0].Details.ShouldContain("Old " + x.Tag);
        log[0].Details.ShouldContain("New " + x.Tag);
        log[1].Details.ShouldContain("Flavel2" + x.Tag);
    });

    /// <summary>A second writer passes the check while the first has not committed yet; the unique violation must end in the same answer.</summary>
    [Fact]
    public async Task Concurrent_inserts_end_in_the_conflict()
    {
        var connectionString = ConnectionString();
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var opened = new NpgsqlConnection(connectionString);
            await opened.OpenAsync(Ct);
            return (IDbConnection)opened;
        });
        var repository = new LibraryRepository(factory, new AdminLogRepository(null!));

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        var tag = Guid.NewGuid().ToString("N")[..12];
        var caller = new LibraryCaller(await NewUserAsync(connection, null, "c"), false);
        var isbn = RandomIsbn();

        try
        {
            var author = (await repository.CreateAuthorAsync(caller, new AuthorData("Race" + tag, null, null), Ct)).Entry!.Id;

            var publisher = await RaceAsync(connection, t => LibraryRepository.CreatePublisherAsync(connection, t, caller,
                new PublisherData("Race " + tag, null), Ct), () => repository.CreatePublisherAsync(caller, new PublisherData("race " + tag, null), Ct));
            (publisher.Second.Status, publisher.Second.ExistingId).ShouldBe((LibraryWriteStatus.NameExists, (int?)publisher.First.Entry!.Id));

            var name = await RaceAsync(connection, t => LibraryRepository.CreateAuthorAsync(connection, t, caller,
                new AuthorData("Twice" + tag, null, null), Ct), () => repository.CreateAuthorAsync(caller, new AuthorData("Twice" + tag, null, null), Ct));
            (name.Second.Status, name.Second.ExistingId).ShouldBe((LibraryWriteStatus.NameExists, (int?)name.First.Entry!.Id));

            var data = new BookData("Race " + tag, null, [author], null, 1, 10, null, null, null, [isbn]);
            var book = await RaceAsync(connection, t => LibraryRepository.CreateBookAsync(connection, t, caller, data, Ct),
                () => repository.CreateBookAsync(caller, data, Ct));
            book.Second.Status.ShouldBe(LibraryWriteStatus.IsbnInUse);
            book.Second.Conflict.ShouldBe(new LibraryIsbnConflict(isbn, book.First.Entry!.Id, "Race " + tag));
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @UserId;
                DELETE FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = @UserId;
                DELETE FROM "unshackled-word"."LibraryPublishers" WHERE "CreatedByUserId" = @UserId;
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = @UserId;
                """, new { caller.UserId });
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

    private static string RandomIsbn()
    {
        var digits = "979" + Random.Shared.Next(100_000_000, 999_999_999);
        var sum = digits.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();

        return digits + (10 - sum % 10) % 10;
    }
}
