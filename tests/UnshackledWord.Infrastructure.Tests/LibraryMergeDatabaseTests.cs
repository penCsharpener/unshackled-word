using System.Data;
using System.Text.Json;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Infrastructure.Books;
using UnshackledWord.Infrastructure.Repositories;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0047.9 against a real Postgres: merging duplicates. The tests of one merge run in a rolled-back transaction; the concurrency tests commit,
/// with a substitute for the admin log (its rows can never be removed), and delete their rows again. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class LibraryMergeDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Ctx(NpgsqlConnection C, IDbTransaction? T, LibraryCaller User, LibraryCaller Other, LibraryCaller Maintainer, string Tag)
    {
        public IAdminLogRepository Log { get; init; } = new AdminLogRepository(null!);

        public async Task<int> AuthorAsync(string lastName, string? firstName = null) =>
            (await InAsync(t => LibraryRepository.CreateAuthorAsync(C, t, User, new AuthorData(lastName + Tag, firstName, null), Ct))).Entry!.Id;

        public async Task<int> PublisherAsync(string name) =>
            (await InAsync(t => LibraryRepository.CreatePublisherAsync(C, t, User, new PublisherData(name + Tag, "London"), Ct))).Entry!.Id;

        public async Task<int> BookAsync(int[] authors, int? publisher = null, int lastPage = 100, params string[] isbns) =>
            (await InAsync(t => LibraryRepository.CreateBookAsync(C, t, User,
                new BookData("Merge " + Tag, null, authors, publisher, 1, lastPage, null, null, null, isbns), Ct))).Entry!.Id;

        public Task<int> ReadingAsync(LibraryCaller reader, int bookId, string state = "open") => C.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."BookReadings" ("UserId", "BookId", "FromPage", "ToPage", "State")
            VALUES (@UserId, @bookId, 1, 90, @state)
            RETURNING "Id"
            """, new { reader.UserId, bookId, state }, T);

        /// <summary>Uses the transaction of the test, or commits one of its own.</summary>
        private async Task<TResult> InAsync<TResult>(Func<IDbTransaction, Task<TResult>> write)
        {
            if (T is not null) return await write(T);

            await using var transaction = await C.BeginTransactionAsync(Ct);
            var result = await write(transaction);
            await transaction.CommitAsync(Ct);

            return result;
        }

        public Task<LibraryWrite<LibraryBook>> MergeBooksAsync(int id, int intoId, LibraryCaller? caller = null) =>
            LibraryRepository.MergeBooksAsync(C, T!, Log, id, intoId, caller ?? Maintainer, Ct);

        public Task<LibraryWrite<LibraryAuthor>> MergeAuthorsAsync(int id, int intoId, LibraryCaller? caller = null) =>
            LibraryRepository.MergeAuthorsAsync(C, T!, Log, id, intoId, caller ?? Maintainer, Ct);

        public Task<LibraryWrite<LibraryPublisher>> MergePublishersAsync(int id, int intoId, LibraryCaller? caller = null) =>
            LibraryRepository.MergePublishersAsync(C, T!, Log, id, intoId, caller ?? Maintainer, Ct);

        public Task<LibraryBook?> GetAsync(int id) => LibraryRepository.GetBookAsync(C, T, id, Ct);

        public Task<LibraryMergeNumbers?> PreviewAsync(LibraryEntryKind kind, int id, int intoId) =>
            LibraryRepository.PreviewMergeAsync(C, T, kind, id, intoId, Ct);

        /// <summary>Every row of the users of the test, to compare before and after.</summary>
        public async Task<string> SnapshotAsync() => string.Join('\n', await C.QueryAsync<string>("""
            SELECT x FROM (
                SELECT 'b ' || to_jsonb(b)::text AS x FROM "unshackled-word"."LibraryBooks" b WHERE b."CreatedByUserId" = ANY(@Users)
                UNION ALL SELECT 'a ' || to_jsonb(a)::text FROM "unshackled-word"."LibraryAuthors" a WHERE a."CreatedByUserId" = ANY(@Users)
                UNION ALL SELECT 'p ' || to_jsonb(p)::text FROM "unshackled-word"."LibraryPublishers" p WHERE p."CreatedByUserId" = ANY(@Users)
                UNION ALL SELECT 'ba ' || to_jsonb(ba)::text FROM "unshackled-word"."LibraryBookAuthors" ba
                    JOIN "unshackled-word"."LibraryBooks" b ON b."Id" = ba."BookId" WHERE b."CreatedByUserId" = ANY(@Users)
                UNION ALL SELECT 'i ' || to_jsonb(i)::text FROM "unshackled-word"."LibraryBookIsbns" i
                    JOIN "unshackled-word"."LibraryBooks" b ON b."Id" = i."BookId" WHERE b."CreatedByUserId" = ANY(@Users)
                UNION ALL SELECT 'r ' || to_jsonb(r)::text FROM "unshackled-word"."BookReadings" r WHERE r."UserId" = ANY(@Users)
                UNION ALL SELECT 'l ' || to_jsonb(l)::text FROM "unshackled-word"."AdminLog" l WHERE l."ActorUserId" = ANY(@Users)
            ) s
            ORDER BY x
            """, new { Users = new[] { User.UserId, Other.UserId, Maintainer.UserId } }, T));

        /// <summary>The one log row of the maintainer.</summary>
        public async Task<(string Action, int? Target, JsonElement Details)> LogAsync()
        {
            var (action, target, details) = await C.QuerySingleAsync<(string, int?, string)>(
                """SELECT "Action", "TargetUserId", "Details"::text FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @UserId""",
                new { Maintainer.UserId }, T);

            return (action, target, JsonDocument.Parse(details).RootElement);
        }
    }

    private static string ConnectionString()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        return connectionString!;
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString());
        await connection.OpenAsync(Ct);

        return connection;
    }

    private static Task<int> NewUserAsync(IDbConnection connection, IDbTransaction? transaction) => connection.QuerySingleAsync<int>("""
        INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
        VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
        RETURNING "Id"
        """, new { Name = "library-merge-" + Guid.NewGuid().ToString("N") }, transaction);

    private static async Task<Ctx> NewContextAsync(NpgsqlConnection connection, IDbTransaction? transaction) => new(connection, transaction,
        new LibraryCaller(await NewUserAsync(connection, transaction), false),
        new LibraryCaller(await NewUserAsync(connection, transaction), false),
        new LibraryCaller(await NewUserAsync(connection, transaction), true), Guid.NewGuid().ToString("N")[..12]);

    private static async Task WithTransactionAsync(Func<Ctx, Task> test)
    {
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(Ct);

        await test(await NewContextAsync(connection, transaction));

        await transaction.RollbackAsync(Ct);
    }

    private static List<int> Ints(JsonElement element) => element.EnumerateArray().Select(e => e.GetInt32()).ToList();

    [Fact]
    public Task Merging_an_author_moves_all_books_drops_the_doubled_row_and_keeps_the_better_position() => WithTransactionAsync(async x =>
    {
        var from = await x.AuthorAsync("J. Owen");
        var into = await x.AuthorAsync("Owen", "John");
        var a = await x.AuthorAsync("Alpha");
        var b = await x.AuthorAsync("Beta");
        var alone = await x.BookAsync([a, from]);
        var better = await x.BookAsync([from, a, into, b]);
        var worse = await x.BookAsync([into, a, from, b]);
        (await x.PreviewAsync(LibraryEntryKind.Author, from, into)).ShouldBe(new LibraryMergeNumbers(3, null, null));

        var write = await x.MergeAuthorsAsync(from, into);

        (write.Status, write.Entry!.Id, write.Entry.BookCount).ShouldBe((LibraryWriteStatus.Ok, into, 3));
        (await x.GetAsync(alone))!.Data.AuthorIds.ShouldBe([a, into]);
        (await x.GetAsync(better))!.Data.AuthorIds.ShouldBe([into, a, b]);
        (await x.GetAsync(worse))!.Data.AuthorIds.ShouldBe([into, a, b]);
        (await x.C.QueryAsync<int>("""
            SELECT "Position"::int4 FROM "unshackled-word"."LibraryBookAuthors" WHERE "BookId" = @better ORDER BY "Position"
            """, new { better }, x.T)).ShouldBe([1, 2, 3]);
        (await LibraryRepository.GetAuthorAsync(x.C, x.T, from, Ct)).ShouldBeNull();

        var (action, target, details) = await x.LogAsync();
        (action, target).ShouldBe((AdminLogActions.LibraryEntryMerged, (int?)x.User.UserId));
        details.GetProperty("entity").GetString().ShouldBe("author");
        (details.GetProperty("id").GetInt32(), details.GetProperty("intoId").GetInt32()).ShouldBe((from, into));
        details.GetProperty("before").GetProperty("lastName").GetString().ShouldBe("J. Owen" + x.Tag);
        Ints(details.GetProperty("bookIds")).ShouldBe([alone, better, worse]);
        details.GetProperty("doubled").EnumerateArray()
            .Select(d => (d.GetProperty("bookId").GetInt32(), d.GetProperty("position").GetInt32(), d.GetProperty("intoPosition").GetInt32()))
            .ShouldBe([(better, 1, 3), (worse, 3, 1)]);
    });

    [Fact]
    public Task Merging_a_publisher_moves_all_books_also_for_the_maintainers_own_entry() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Flavel");
        var from = (await LibraryRepository.CreatePublisherAsync(x.C, x.T!, x.Maintainer, new PublisherData("Old " + x.Tag, "Leeds"), Ct)).Entry!.Id;
        var into = await x.PublisherAsync("New ");
        var first = await x.BookAsync([author], from);
        var second = await x.BookAsync([author], from);
        var third = await x.BookAsync([author], into);
        (await x.PreviewAsync(LibraryEntryKind.Publisher, from, into)).ShouldBe(new LibraryMergeNumbers(2, null, null));

        var write = await x.MergePublishersAsync(from, into);

        (write.Status, write.Entry!.BookCount).ShouldBe((LibraryWriteStatus.Ok, 3));
        foreach (var book in new[] { first, second, third }) (await x.GetAsync(book))!.Data.PublisherId.ShouldBe(into);
        (await LibraryRepository.GetPublisherAsync(x.C, x.T, from, Ct)).ShouldBeNull();

        var (action, target, details) = await x.LogAsync();
        (action, target).ShouldBe((AdminLogActions.LibraryEntryMerged, (int?)x.Maintainer.UserId));
        (details.GetProperty("entity").GetString(), details.GetProperty("id").GetInt32()).ShouldBe(("publisher", from));
        details.GetProperty("before").GetProperty("place").GetString().ShouldBe("Leeds");
        Ints(details.GetProperty("bookIds")).ShouldBe([first, second]);
    });

    [Fact]
    public Task Merging_a_book_moves_readings_and_isbns_and_leaves_the_remaining_book_alone() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Sibbes");
        var other = await x.AuthorAsync("Brooks");
        var publisher = await x.PublisherAsync("Banner ");
        var (isbn1, isbn2, isbn3) = (RandomIsbn(), RandomIsbn(), RandomIsbn());
        var from = await x.BookAsync([author, other], publisher, 100, isbn1, isbn2);
        var into = await x.BookAsync([other], null, 100, isbn3);
        var open = await x.ReadingAsync(x.User, from);
        var finished = await x.ReadingAsync(x.Other, from, "finished");
        var otherOpen = await x.ReadingAsync(x.Other, into);
        await x.C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."BookReadingEntries" ("ReadingId", "FromPage", "ToPage") VALUES (@open, 1, 5)
            """, new { open }, x.T);
        var before = (await x.GetAsync(into))!.Data;
        (await x.PreviewAsync(LibraryEntryKind.Book, from, into)).ShouldBe(new LibraryMergeNumbers(null, 2, 2, Notes: 0));

        var write = await x.MergeBooksAsync(from, into);

        write.Status.ShouldBe(LibraryWriteStatus.Ok);
        var after = write.Entry!.Data;
        after.Isbns.ShouldBe(new[] { isbn1, isbn2, isbn3 }.Order(StringComparer.Ordinal));
        (after.Title, after.PublisherId, after.LastPage).ShouldBe((before.Title, before.PublisherId, before.LastPage));
        after.AuthorIds.ShouldBe(before.AuthorIds);
        (await x.GetAsync(from)).ShouldBeNull();
        (await x.C.QueryAsync<(int, int, int)>("""
            SELECT "Id", "BookId", "ToPage" FROM "unshackled-word"."BookReadings" WHERE "Id" = ANY(@Ids) ORDER BY "Id"
            """, new { Ids = new[] { open, finished, otherOpen } }, x.T)).ShouldBe([(open, into, 90), (finished, into, 90), (otherOpen, into, 90)]);
        (await x.C.ExecuteScalarAsync<int>("""
            SELECT count(*)::int4 FROM "unshackled-word"."BookReadingEntries" WHERE "ReadingId" = @open
            """, new { open }, x.T)).ShouldBe(1);

        var (action, target, details) = await x.LogAsync();
        (action, target).ShouldBe((AdminLogActions.LibraryEntryMerged, (int?)x.User.UserId));
        (details.GetProperty("entity").GetString(), details.GetProperty("id").GetInt32(), details.GetProperty("intoId").GetInt32())
            .ShouldBe(("book", from, into));
        var deleted = details.GetProperty("before");
        Ints(deleted.GetProperty("authorIds")).ShouldBe([author, other]);
        deleted.GetProperty("authors")[0].GetProperty("lastName").GetString().ShouldBe("Sibbes" + x.Tag);
        deleted.GetProperty("publisher").GetProperty("name").GetString().ShouldBe("Banner " + x.Tag);
        deleted.GetProperty("isbns").EnumerateArray().Select(i => i.GetString()).ShouldBe(new[] { isbn1, isbn2 }.Order(StringComparer.Ordinal));
        deleted.GetProperty("createdByUserId").GetInt32().ShouldBe(x.User.UserId);
        Ints(details.GetProperty("readingIds")).ShouldBe([open, finished]);
        details.EnumerateObject().Select(p => p.Name).ShouldBe(["entity", "id", "intoId", "before", "readingIds", "noteIds"], ignoreOrder: true);
    });

    [Fact]
    public Task A_refused_merge_changes_nothing() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Boston");
        var author2 = await x.AuthorAsync("Boston2");
        var publisher = await x.PublisherAsync("One ");
        var publisher2 = await x.PublisherAsync("Two ");
        var book = await x.BookAsync([author], publisher, 100, RandomIsbn());
        var longer = await x.BookAsync([author], publisher, 120);
        var read = await x.BookAsync([author], publisher, 100);
        await x.ReadingAsync(x.User, book);
        await x.ReadingAsync(x.User, read);
        var before = await x.SnapshotAsync();

        (await x.MergeBooksAsync(book, longer)).Status.ShouldBe(LibraryWriteStatus.PagesDiffer);
        (await x.PreviewAsync(LibraryEntryKind.Book, book, longer))!.Refusal.ShouldBe(LibraryWriteStatus.PagesDiffer);
        (await x.MergeBooksAsync(book, read)).Status.ShouldBe(LibraryWriteStatus.BothReading);
        (await x.PreviewAsync(LibraryEntryKind.Book, book, read)).ShouldBe(new LibraryMergeNumbers(null, 1, 1, LibraryWriteStatus.BothReading, 0));

        // the creator is not a maintainer
        (await x.MergeBooksAsync(book, longer, x.User)).Status.ShouldBe(LibraryWriteStatus.Forbidden);
        (await x.MergeAuthorsAsync(author, author2, x.User)).Status.ShouldBe(LibraryWriteStatus.Forbidden);
        (await x.MergePublishersAsync(publisher, publisher2, x.User)).Status.ShouldBe(LibraryWriteStatus.Forbidden);

        (await x.MergeBooksAsync(book, book)).Status.ShouldBe(LibraryWriteStatus.SameEntry);
        (await x.MergeAuthorsAsync(author, author)).Status.ShouldBe(LibraryWriteStatus.SameEntry);
        (await x.MergePublishersAsync(publisher, publisher)).Status.ShouldBe(LibraryWriteStatus.SameEntry);

        foreach (var (id, intoId) in new[] { (int.MaxValue, book), (book, int.MaxValue) })
        {
            (await x.MergeBooksAsync(id, intoId)).Status.ShouldBe(LibraryWriteStatus.NotFound);
            (await x.PreviewAsync(LibraryEntryKind.Book, id, intoId)).ShouldBeNull();
        }

        (await x.MergeAuthorsAsync(int.MaxValue, author)).Status.ShouldBe(LibraryWriteStatus.NotFound);
        (await x.MergeAuthorsAsync(author, int.MaxValue)).Status.ShouldBe(LibraryWriteStatus.NotFound);
        (await x.MergePublishersAsync(int.MaxValue, publisher)).Status.ShouldBe(LibraryWriteStatus.NotFound);
        (await x.MergePublishersAsync(publisher, int.MaxValue)).Status.ShouldBe(LibraryWriteStatus.NotFound);
        (await x.PreviewAsync(LibraryEntryKind.Author, author, int.MaxValue)).ShouldBeNull();
        (await x.PreviewAsync(LibraryEntryKind.Publisher, int.MaxValue, publisher)).ShouldBeNull();

        (await x.SnapshotAsync()).ShouldBe(before);
    });

    [Fact]
    public Task The_full_lists_are_paged_past_the_limit_of_the_dropdown() => WithTransactionAsync(async x =>
    {
        var author = await x.AuthorAsync("Paged00");
        for (var i = 1; i <= LibraryRules.PageSize; i++)
        {
            await x.AuthorAsync($"Paged{i:00}");
            await x.PublisherAsync($"Paged{i:00} ");
        }

        await x.BookAsync([author]);

        var first = await LibraryRepository.PageAuthorsAsync(x.C, x.T, x.Tag, 1, Ct);
        var second = await LibraryRepository.PageAuthorsAsync(x.C, x.T, x.Tag, 2, Ct);
        var publishers = await LibraryRepository.PagePublishersAsync(x.C, x.T, x.Tag, 1, Ct);

        (first.Total, first.Entries.Count, second.Entries.Count).ShouldBe((51, 50, 1));
        (first.Entries[0].Id, first.Entries[0].BookCount).ShouldBe((author, 1));
        (publishers.Total, publishers.Entries.Count).ShouldBe((50, 50));
        (await LibraryRepository.ListAuthorsAsync(x.C, x.T, x.Tag, Ct)).Count.ShouldBe(LibraryRules.MaxNameHits);
    });

    /// <summary>Commits; <paramref name="test"/> gets the context and a repository whose merges write no admin log.</summary>
    private static async Task CommittedAsync(Func<Ctx, LibraryRepository, Task> test)
    {
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ => (IDbConnection)await OpenAsync());
        var log = Substitute.For<IAdminLogRepository>();

        await using var connection = await OpenAsync();
        var x = (await NewContextAsync(connection, null)) with { Log = log };
        try
        {
            await test(x, new LibraryRepository(factory, log));
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."StudyGoals" WHERE "UserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."BookReadings" WHERE "UserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."BookNotes" WHERE "UserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."LibraryPublishers" WHERE "CreatedByUserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = ANY(@Users);
                """, new { Users = new[] { x.User.UserId, x.Other.UserId, x.Maintainer.UserId } });
        }
    }

    [Fact]
    public Task Opposite_merges_at_the_same_time_end_in_one_merge_and_one_not_found() => CommittedAsync(async (x, repository) =>
    {
        for (var round = 0; round < 5; round++)
        {
            var a = await x.AuthorAsync($"A{round}");
            var b = await x.AuthorAsync($"B{round}");
            var p = await x.PublisherAsync($"P{round} ");
            var q = await x.PublisherAsync($"Q{round} ");
            var first = await x.BookAsync([a], p);
            var second = await x.BookAsync([b], q);

            var authors = await Task.WhenAll(
                Task.Run(() => repository.MergeAuthorsAsync(a, b, x.Maintainer, Ct), Ct),
                Task.Run(() => repository.MergeAuthorsAsync(b, a, x.Maintainer, Ct), Ct));
            var publishers = await Task.WhenAll(
                Task.Run(() => repository.MergePublishersAsync(p, q, x.Maintainer, Ct), Ct),
                Task.Run(() => repository.MergePublishersAsync(q, p, x.Maintainer, Ct), Ct));
            var books = await Task.WhenAll(
                Task.Run(() => repository.MergeBooksAsync(first, second, x.Maintainer, Ct), Ct),
                Task.Run(() => repository.MergeBooksAsync(second, first, x.Maintainer, Ct), Ct));

            LibraryWriteStatus[] expected = [LibraryWriteStatus.Ok, LibraryWriteStatus.NotFound];
            authors.Select(w => w.Status).ShouldBe(expected, ignoreOrder: true);
            publishers.Select(w => w.Status).ShouldBe(expected, ignoreOrder: true);
            books.Select(w => w.Status).ShouldBe(expected, ignoreOrder: true);
        }
    });

    [Fact]
    public Task A_reading_started_or_an_isbn_added_during_a_merge_loses_nothing() => CommittedAsync(async (x, repository) =>
    {
        var author = await x.AuthorAsync("Race");
        var from = await x.BookAsync([author]);
        var into = await x.BookAsync([author]);

        Task<ReadingWrite> StartAsync(NpgsqlConnection connection, IDbTransaction transaction, LibraryCaller reader, int bookId) =>
            ReadingRepository.CreateAsync(connection, transaction, reader.UserId, new NewReading(bookId, null, null, null, "open"), "Europe/Berlin",
                DateTimeOffset.UtcNow, Ct);

        // a reading and an ISBN written, not yet committed: the merge waits and takes both along
        var isbn = RandomIsbn();
        await using var writer = await OpenAsync();
        Task<LibraryWrite<LibraryBook>> merge;
        int readingId;
        await using (var transaction = await writer.BeginTransactionAsync(Ct))
        {
            readingId = (await StartAsync(writer, transaction, x.User, from)).Reading!.Id;
            var data = new BookData("Merge " + x.Tag, null, [author], null, 1, 100, null, null, null, [isbn]);
            (await LibraryRepository.UpdateBookAsync(writer, transaction, x.Log, from, x.User, data, Ct)).Status.ShouldBe(LibraryWriteStatus.Ok);
            merge = Task.Run(() => repository.MergeBooksAsync(from, into, x.Maintainer, Ct), Ct);
            await BlockedAsync(merge);
            await transaction.CommitAsync(Ct);
        }

        var merged = await merge;
        merged.Status.ShouldBe(LibraryWriteStatus.Ok);
        merged.Entry!.Data.Isbns.ShouldBe([isbn]);
        (await x.C.ExecuteScalarAsync<int>("""SELECT "BookId" FROM "unshackled-word"."BookReadings" WHERE "Id" = @readingId""", new { readingId }))
            .ShouldBe(into);

        // the merge first: the writers of the deleted book wait and are refused
        var other = await x.BookAsync([author]);
        var late = new BookData("Merge " + x.Tag, null, [author], null, 1, 100, null, null, null, [RandomIsbn()]);
        await using var merger = await OpenAsync();
        Task<LibraryWrite<LibraryBook>> update;
        Task<ReadingWrite> start;
        await using var starter = await OpenAsync();
        await using var startTransaction = await starter.BeginTransactionAsync(Ct);
        await using (var transaction = await merger.BeginTransactionAsync(Ct))
        {
            (await LibraryRepository.MergeBooksAsync(merger, transaction, x.Log, other, into, x.Maintainer, Ct)).Status.ShouldBe(LibraryWriteStatus.Ok);
            update = Task.Run(() => repository.UpdateBookAsync(other, x.User, late, Ct), Ct);
            start = Task.Run(() => StartAsync(starter, startTransaction, x.Other, other), Ct);
            await BlockedAsync(update);
            await BlockedAsync(start);
            await transaction.CommitAsync(Ct);
        }

        (await update).Status.ShouldBe(LibraryWriteStatus.NotFound);
        (await start).Status.ShouldBe(ReadingWriteStatus.UnknownBook);
    });

    /// <summary>The goal holds a reading of the merged book and then starts another book, for which it needs the table the merge has locked.</summary>
    [Fact]
    public Task A_study_goal_that_starts_a_book_during_a_merge_does_not_deadlock() => CommittedAsync(async (x, repository) =>
    {
        var author = await x.AuthorAsync("Goal");
        var from = await x.BookAsync([author]);
        var into = await x.BookAsync([author]);
        var third = await x.BookAsync([author]);
        var due = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);
        await ReadingRepository.CreateAsync(x.C, null!, x.User.UserId, new NewReading(from, null, null, null, "open"), "Europe/Berlin",
            DateTimeOffset.UtcNow, Ct);

        await using var writer = await OpenAsync();
        Task<LibraryWrite<LibraryBook>> merge;
        await using (var transaction = await writer.BeginTransactionAsync(Ct))
        {
            var goal = await StudyGoalRepository.CreateAsync(writer, transaction, x.User.UserId, new StudyGoalData("Goal", due, "open", [from]),
                "Europe/Berlin", DateTimeOffset.UtcNow, Ct);
            merge = Task.Run(() => repository.MergeBooksAsync(from, into, x.Maintainer, Ct), Ct);
            await BlockedAsync(merge);
            var changed = await StudyGoalRepository.UpdateAsync(writer, transaction, x.User.UserId, goal.Goal!.Id,
                new StudyGoalData("Goal", due, "open", [from, third]), "Europe/Berlin", DateTimeOffset.UtcNow, Ct);
            changed.Status.ShouldBe(StudyGoalWriteStatus.Ok);
            await transaction.CommitAsync(Ct);
        }

        (await merge).Status.ShouldBe(LibraryWriteStatus.Ok);
        (await StudyGoalRepository.ListAsync(x.C, null, x.User.UserId, null, Ct)).Single().Readings.Count.ShouldBe(2);
    });

    [Fact]
    public Task A_new_book_and_a_delete_of_a_merged_entry_wait_for_the_merge_without_deadlock() => CommittedAsync(async (x, repository) =>
    {
        var from = await x.AuthorAsync("From");
        var into = await x.AuthorAsync("Into");
        var publisher = await x.PublisherAsync("From ");
        var remaining = await x.PublisherAsync("Into ");

        await using var merger = await OpenAsync();
        Task<LibraryWrite<LibraryBook>> create;
        Task<LibraryWrite<LibraryPublisher>> delete;
        await using (var transaction = await merger.BeginTransactionAsync(Ct))
        {
            (await LibraryRepository.MergeAuthorsAsync(merger, transaction, x.Log, from, into, x.Maintainer, Ct)).Status.ShouldBe(LibraryWriteStatus.Ok);
            create = Task.Run(() => repository.CreateBookAsync(x.User,
                new BookData("Late " + x.Tag, null, [from], null, 1, 10, null, null, null, []), Ct), Ct);
            delete = Task.Run(() => repository.DeletePublisherAsync(publisher, x.User, Ct), Ct);
            await BlockedAsync(create);
            await BlockedAsync(delete);
            // the same transaction goes on to the publisher that somebody is deleting
            (await LibraryRepository.MergePublishersAsync(merger, transaction, x.Log, publisher, remaining, x.Maintainer, Ct)).Status
                .ShouldBe(LibraryWriteStatus.Ok);
            await transaction.CommitAsync(Ct);
        }

        (await create).Status.ShouldBe(LibraryWriteStatus.UnknownAuthor);
        (await delete).Status.ShouldBe(LibraryWriteStatus.NotFound);
    });

    private static async Task BlockedAsync(Task task)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        task.IsCompleted.ShouldBeFalse();
    }

    private static string RandomIsbn()
    {
        var digits = "979" + Random.Shared.Next(100_000_000, 999_999_999);
        var sum = digits.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();

        return digits + (10 - sum % 10) % 10;
    }
}
