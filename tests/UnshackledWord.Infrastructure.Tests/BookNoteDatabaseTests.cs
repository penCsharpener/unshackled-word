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
/// Roadmap 0047.13 against a real Postgres (migration 0093): <see cref="BookNoteRepository"/>, and deleting and merging books with notes. One rolled-back
/// transaction per test; the tests with two connections commit, with a substitute for the admin log, and delete their rows again. Needs
/// <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class BookNoteDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Ctx(NpgsqlConnection C, NpgsqlTransaction? T, int UserA, int UserB, LibraryCaller Maintainer, int AuthorId, int First, int Second)
    {
        public Task<BookNoteWrite> CreateAsync(int userId, int bookId, int? from = null, int? to = null, int? line = null, string body = "Text") =>
            BookNoteRepository.CreateAsync(C, T!, userId, bookId, new BookNoteData(from, to, line, body), Ct);

        public Task<IReadOnlyList<StoredBookNote>> ListAsync(int userId, int bookId) => BookNoteRepository.ListAsync(C, T, userId, bookId, Ct);

        public Task FillAsync(int userId, int bookId, int count) => C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."BookNotes" ("UserId", "BookId", "BodyMarkdown")
            SELECT @userId, @bookId, 'Filled ' || i FROM generate_series(1, @count) i
            """, new { userId, bookId, count }, T);
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);

        return connection;
    }

    private static async Task<Ctx> NewContextAsync(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        Task<int> NewUserAsync() => connection.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = "book-note-" + Guid.NewGuid().ToString("N") }, transaction);

        var a = await NewUserAsync();
        var b = await NewUserAsync();
        var maintainer = new LibraryCaller(await NewUserAsync(), true);
        var author = (await LibraryRepository.CreateAuthorAsync(connection, transaction, maintainer,
            new AuthorData("Owen" + Guid.NewGuid().ToString("N")[..12], "John", null), Ct)).Entry!.Id;

        async Task<int> BookAsync(string title) => (await LibraryRepository.CreateBookAsync(connection, transaction, maintainer,
            new BookData(title, null, [author], null, 1, 100, null, null, null, []), Ct)).Entry!.Id;

        return new Ctx(connection, transaction, a, b, maintainer, author, await BookAsync("beta"), await BookAsync("Alpha"));
    }

    private static async Task WithTransactionAsync(Func<Ctx, Task> test)
    {
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(Ct);

        await test(await NewContextAsync(connection, transaction));

        await transaction.RollbackAsync(Ct);
    }

    [Fact]
    public Task Notes_are_ordered_by_page_line_last_page_and_creation() => WithTransactionAsync(async x =>
    {
        (int? From, int? To, int? Line, string Body)[] sorted =
        [
            (null, null, null, "whole 1"), (null, null, null, "whole 2"),
            (9, null, null, "a"),
            (34, null, null, "b"), (34, 35, null, "c"), (34, 36, null, "d"),
            (34, null, 2, "e 1"), (34, null, 2, "e 2"), (34, 36, 2, "f"), (34, null, 12, "g"),
            (100, null, null, "h"), (5000, null, null, "outside the book"),
        ];
        // the notes of equal reference keep their order of creation
        foreach (var i in new[] { 11, 6, 9, 0, 3, 8, 7, 5, 10, 2, 1, 4 })
        {
            var (from, to, line, body) = sorted[i];
            (await x.CreateAsync(x.UserA, x.First, from, to, line, body)).Status.ShouldBe(BookNoteWriteStatus.Ok);
        }

        (await x.ListAsync(x.UserA, x.First)).Select(n => (n.Data.FromPage, n.Data.ToPage, n.Data.Line, n.Data.BodyMarkdown)).ShouldBe(sorted);
    });

    [Fact]
    public Task A_note_belongs_to_its_author_only() => WithTransactionAsync(async x =>
    {
        var note = (await x.CreateAsync(x.UserA, x.First, 34, line: 12)).Note!;
        (note.BookId, note.Data, note.CreatedAt.Offset).ShouldBe((x.First, new BookNoteData(34, null, 12, "Text"), TimeSpan.Zero));
        var change = new BookNoteData(1, 2, 3, "Stolen");

        (await x.ListAsync(x.UserB, x.First)).ShouldBeEmpty();
        (await BookNoteRepository.ListBooksAsync(x.C, x.T, x.UserB, Ct)).ShouldBeEmpty();
        (await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserB, note.Id, change, note.UpdatedAt, Ct)).Status.ShouldBe(BookNoteWriteStatus.NotFound);
        (await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserB, Guid.NewGuid(), change, note.UpdatedAt, Ct)).Status
            .ShouldBe(BookNoteWriteStatus.NotFound);
        (await BookNoteRepository.DeleteAsync(x.C, x.T, x.UserB, note.Id, Ct)).ShouldBeFalse();

        (await x.ListAsync(x.UserA, x.First)).ShouldBe([note]);
        (await BookNoteRepository.DeleteAsync(x.C, x.T, x.UserA, note.Id, Ct)).ShouldBeTrue();
        (await BookNoteRepository.DeleteAsync(x.C, x.T, x.UserA, note.Id, Ct)).ShouldBeFalse();
        (await x.ListAsync(x.UserA, x.First)).ShouldBeEmpty();
    });

    [Fact]
    public Task A_change_from_an_old_copy_is_refused() => WithTransactionAsync(async x =>
    {
        var loaded = (await x.CreateAsync(x.UserA, x.First, 34, 36, 12)).Note!;

        var changed = (await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserA, loaded.Id, new BookNoteData(null, null, null, "New"), loaded.UpdatedAt,
            Ct)).Note!;
        var late = await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserA, loaded.Id, new BookNoteData(1, null, null, "Late"), loaded.UpdatedAt, Ct);

        changed.Data.ShouldBe(new BookNoteData(null, null, null, "New"));
        changed.CreatedAt.ShouldBe(loaded.CreatedAt);
        changed.UpdatedAt.ShouldBeGreaterThan(loaded.UpdatedAt);
        late.Status.ShouldBe(BookNoteWriteStatus.Changed);
        // what a browser sends back after JSON still fits
        var sent = JsonSerializer.Deserialize<DateTimeOffset>(JsonSerializer.Serialize(changed.UpdatedAt));
        (await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserA, loaded.Id, changed.Data, sent, Ct)).Status.ShouldBe(BookNoteWriteStatus.Ok);
    });

    [Fact]
    public Task The_501st_note_of_a_user_on_a_book_is_refused() => WithTransactionAsync(async x =>
    {
        await x.FillAsync(x.UserA, x.First, BookNoteRules.MaxNotesPerBook - 1);

        var last = await x.CreateAsync(x.UserA, x.First);
        last.Status.ShouldBe(BookNoteWriteStatus.Ok);
        (await x.CreateAsync(x.UserA, x.First)).Status.ShouldBe(BookNoteWriteStatus.TooMany);

        (await x.CreateAsync(x.UserA, x.Second)).Status.ShouldBe(BookNoteWriteStatus.Ok);
        (await x.CreateAsync(x.UserB, x.First)).Status.ShouldBe(BookNoteWriteStatus.Ok);
        (await x.CreateAsync(x.UserA, int.MaxValue)).Status.ShouldBe(BookNoteWriteStatus.UnknownBook);
        (await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserA, last.Note!.Id, last.Note.Data, last.Note.UpdatedAt, Ct)).Status
            .ShouldBe(BookNoteWriteStatus.Ok);
    });

    [Fact]
    public Task The_books_with_notes_come_by_title_with_their_number() => WithTransactionAsync(async x =>
    {
        await x.FillAsync(x.UserA, x.First, 2);
        await x.FillAsync(x.UserA, x.Second, 1);
        await x.FillAsync(x.UserB, x.Second, 5);

        var books = await BookNoteRepository.ListBooksAsync(x.C, x.T, x.UserA, Ct);

        books.Select(b => (b.Id, b.Title, b.Notes, b.Authors.Single().Id)).ShouldBe([(x.Second, "Alpha", 1, x.AuthorId), (x.First, "beta", 2, x.AuthorId)]);
    });

    [Theory]
    [InlineData(null, 5, null, "BookNotes_Page_CK")]
    [InlineData(null, null, 5, "BookNotes_Page_CK")]
    [InlineData(0, null, null, "BookNotes_Page_CK")]
    [InlineData(5, 5, null, "BookNotes_ToPage_CK")]
    [InlineData(5, 10_001, null, "BookNotes_ToPage_CK")]
    [InlineData(5, null, 201, "BookNotes_Line_CK")]
    public Task A_wrong_reference_is_refused_by_the_table(int? from, int? to, int? line, string constraint) => WithTransactionAsync(async x =>
        (await Should.ThrowAsync<PostgresException>(() => x.CreateAsync(x.UserA, x.First, from, to, line))).ConstraintName.ShouldBe(constraint));

    [Fact]
    public Task The_admin_log_takes_every_action() => WithTransactionAsync(async x =>
    {
        var log = new AdminLogRepository(null!);
        foreach (var action in AdminLogActions.All) await log.AppendAsync(new AdminLogEntry(x.Maintainer.UserId, action), x.T, Ct);
    });

    [Fact]
    public Task A_book_with_a_note_of_anybody_cannot_be_deleted() => WithTransactionAsync(async x =>
    {
        var log = new AdminLogRepository(null!);
        var note = (await x.CreateAsync(x.UserB, x.First)).Note!;

        var refused = await LibraryRepository.DeleteBookAsync(x.C, x.T!, log, x.First, x.Maintainer, Ct);

        // nothing in the answer but the status
        refused.ShouldBe(new LibraryWrite<LibraryBook>(LibraryWriteStatus.InUse));
        await BookNoteRepository.DeleteAsync(x.C, x.T, x.UserB, note.Id, Ct);
        (await LibraryRepository.DeleteBookAsync(x.C, x.T!, log, x.First, x.Maintainer, Ct)).Status.ShouldBe(LibraryWriteStatus.Ok);
    });

    [Fact]
    public Task A_merge_moves_the_notes_of_all_users_and_logs_ids_only() => WithTransactionAsync(async x =>
    {
        var a = (await x.CreateAsync(x.UserA, x.First, 34, line: 12, body: "Secret of A")).Note!;
        var b = (await x.CreateAsync(x.UserB, x.First, body: "Secret of B")).Note!;
        var there = (await x.CreateAsync(x.UserA, x.Second, 40)).Note!;
        (await LibraryRepository.PreviewMergeAsync(x.C, x.T, LibraryEntryKind.Book, x.First, x.Second, Ct))
            .ShouldBe(new LibraryMergeNumbers(null, 0, 0, Notes: 2));

        var merge = await LibraryRepository.MergeBooksAsync(x.C, x.T!, new AdminLogRepository(null!), x.First, x.Second, x.Maintainer, Ct);

        merge.Status.ShouldBe(LibraryWriteStatus.Ok);
        // only the book is another one: an edit begun before the merge can still be saved
        (await x.ListAsync(x.UserA, x.Second)).ShouldBe([a with { BookId = x.Second }, there]);
        (await x.ListAsync(x.UserB, x.Second)).ShouldBe([b with { BookId = x.Second }]);
        (await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserA, a.Id, a.Data, a.UpdatedAt, Ct)).Status.ShouldBe(BookNoteWriteStatus.Ok);

        var details = await x.C.QuerySingleAsync<string>(
            """SELECT "Details"::text FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @UserId""", new { x.Maintainer.UserId }, x.T);
        details.ShouldNotContain("Secret");
        JsonDocument.Parse(details).RootElement.GetProperty("noteIds").EnumerateArray().Select(i => i.GetGuid()).ShouldBe([a.Id, b.Id], ignoreOrder: true);
    });

    [Fact]
    public Task A_merge_past_the_limit_keeps_all_notes() => WithTransactionAsync(async x =>
    {
        await x.FillAsync(x.UserA, x.First, 300);
        await x.FillAsync(x.UserA, x.Second, 300);

        (await LibraryRepository.MergeBooksAsync(x.C, x.T!, new AdminLogRepository(null!), x.First, x.Second, x.Maintainer, Ct)).Status
            .ShouldBe(LibraryWriteStatus.Ok);

        var notes = await x.ListAsync(x.UserA, x.Second);
        notes.Count.ShouldBe(600);
        (await x.CreateAsync(x.UserA, x.Second)).Status.ShouldBe(BookNoteWriteStatus.TooMany);
        (await BookNoteRepository.UpdateAsync(x.C, x.T!, x.UserA, notes[0].Id, notes[0].Data, notes[0].UpdatedAt, Ct)).Status
            .ShouldBe(BookNoteWriteStatus.Ok);
    });

    /// <summary>Commits; the repositories open connections of their own.</summary>
    private static async Task CommittedAsync(Func<Ctx, LibraryRepository, BookNoteRepository, Task> test)
    {
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ => (IDbConnection)await OpenAsync());

        await using var connection = await OpenAsync();
        Ctx x;
        await using (var transaction = await connection.BeginTransactionAsync(Ct))
        {
            x = await NewContextAsync(connection, transaction) with { T = null };
            await transaction.CommitAsync(Ct);
        }

        try
        {
            await test(x, new LibraryRepository(factory, Substitute.For<IAdminLogRepository>()), new BookNoteRepository(factory));
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."BookNotes" WHERE "UserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = ANY(@Users);
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = ANY(@Users);
                """, new { Users = new[] { x.UserA, x.UserB, x.Maintainer.UserId } });
        }
    }

    private static readonly BookNoteData Plain = new(34, null, 12, "Text");

    private static async Task BlockedAsync(Task task)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        task.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public Task A_note_written_before_a_merge_moves_and_one_after_it_finds_no_book() => CommittedAsync(async (x, library, notes) =>
    {
        // the note is written, not yet committed: the merge waits and takes it along
        await using var writer = await OpenAsync();
        Task<LibraryWrite<LibraryBook>> merge;
        StoredBookNote note;
        await using (var transaction = await writer.BeginTransactionAsync(Ct))
        {
            note = (await BookNoteRepository.CreateAsync(writer, transaction, x.UserA, x.First, Plain, Ct)).Note!;
            merge = Task.Run(() => library.MergeBooksAsync(x.First, x.Second, x.Maintainer, Ct), Ct);
            await BlockedAsync(merge);
            await transaction.CommitAsync(Ct);
        }

        (await merge).Status.ShouldBe(LibraryWriteStatus.Ok);
        (await notes.ListAsync(x.UserA, x.Second, Ct)).ShouldBe([note with { BookId = x.Second }]);

        // the merge first: the new note waits and is refused, a change of a moved note waits and is stored
        var third = (await library.CreateBookAsync(x.Maintainer, new BookData("Third", null, [x.AuthorId], null, 1, 100, null, null, null, []), Ct)).Entry!.Id;
        Task<BookNoteWrite> late;
        Task<BookNoteWrite> change;
        await using (var transaction = await writer.BeginTransactionAsync(Ct))
        {
            (await LibraryRepository.MergeBooksAsync(writer, transaction, Substitute.For<IAdminLogRepository>(), x.Second, third, x.Maintainer, Ct)).Status
                .ShouldBe(LibraryWriteStatus.Ok);
            late = Task.Run(() => notes.CreateAsync(x.UserB, x.Second, Plain, Ct), Ct);
            change = Task.Run(() => notes.UpdateAsync(x.UserA, note.Id, Plain with { BodyMarkdown = "New" }, note.UpdatedAt, Ct), Ct);
            await BlockedAsync(late);
            await BlockedAsync(change);
            await transaction.CommitAsync(Ct);
        }

        (await late).Status.ShouldBe(BookNoteWriteStatus.UnknownBook);
        var changed = await change;
        (changed.Status, changed.Note!.BookId, changed.Note.Data.BodyMarkdown).ShouldBe((BookNoteWriteStatus.Ok, third, "New"));
    });

    [Fact]
    public Task New_notes_and_opposite_merges_at_the_same_time_lose_nothing_and_do_not_deadlock() => CommittedAsync(async (x, library, notes) =>
    {
        var writes = Enumerable.Range(0, 20).Select(i => Task.Run(
            () => notes.CreateAsync(i % 2 == 0 ? x.UserA : x.UserB, i % 4 < 2 ? x.First : x.Second, Plain, Ct), Ct)).ToList();
        var merges = await Task.WhenAll(
            Task.Run(() => library.MergeBooksAsync(x.First, x.Second, x.Maintainer, Ct), Ct),
            Task.Run(() => library.MergeBooksAsync(x.Second, x.First, x.Maintainer, Ct), Ct));
        var results = await Task.WhenAll(writes);

        merges.Select(m => m.Status).ShouldBe([LibraryWriteStatus.Ok, LibraryWriteStatus.NotFound], ignoreOrder: true);
        results.ShouldAllBe(r => r.Status == BookNoteWriteStatus.Ok || r.Status == BookNoteWriteStatus.UnknownBook);
        var left = merges[0].Status == LibraryWriteStatus.Ok ? x.Second : x.First;
        var stored = (await notes.ListAsync(x.UserA, left, Ct)).Concat(await notes.ListAsync(x.UserB, left, Ct)).Select(n => n.Id);
        stored.ShouldBe(results.Where(r => r.Note is not null).Select(r => r.Note!.Id), ignoreOrder: true);
    });

    [Fact]
    public Task Two_notes_at_the_same_time_do_not_pass_the_limit() => CommittedAsync(async (x, _, notes) =>
    {
        await x.FillAsync(x.UserA, x.First, BookNoteRules.MaxNotesPerBook - 1);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => notes.CreateAsync(x.UserA, x.First, Plain, Ct), Ct)));

        results.Count(r => r.Status == BookNoteWriteStatus.Ok).ShouldBe(1);
        results.Count(r => r.Status == BookNoteWriteStatus.TooMany).ShouldBe(3);
    });

    [Fact]
    public Task A_note_written_during_a_delete_keeps_the_book() => CommittedAsync(async (x, library, _) =>
    {
        await using var writer = await OpenAsync();
        Task<LibraryWrite<LibraryBook>> delete;
        await using (var transaction = await writer.BeginTransactionAsync(Ct))
        {
            await BookNoteRepository.CreateAsync(writer, transaction, x.UserA, x.First, Plain, Ct);
            delete = Task.Run(() => library.DeleteBookAsync(x.First, x.Maintainer, Ct), Ct);
            await BlockedAsync(delete);
            await transaction.CommitAsync(Ct);
        }

        (await delete).Status.ShouldBe(LibraryWriteStatus.InUse);
    });
}
