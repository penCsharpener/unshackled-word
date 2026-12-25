using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Infrastructure.PrintLayouts;
using UnshackledWord.Infrastructure.Repositories;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0040.8 against a real Postgres (migration 0076): <see cref="PrintLayoutRepository"/> and the constraints of the tables. One rolled-back
/// transaction per test, fresh users. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
public class PrintLayoutDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Isbn1 = "9783161484100";
    private const string Isbn2 = "9780306406157";

    private sealed record Ctx(IDbConnection C, IDbTransaction T, PrintLayoutCaller Maintainer, PrintLayoutCaller Author, PrintLayoutCaller Stranger)
    {
        public CancellationToken Ct => TestContext.Current.CancellationToken;
        public IAdminLogRepository Log { get; } = new AdminLogRepository(null!);

        public Task<PrintLayoutWrite> CreateAsync(PrintLayoutCaller caller, PrintLayoutData data) => PrintLayoutRepository.CreateAsync(C, T, Log, caller, data, Ct);

        public Task<PrintLayoutWrite> UpdateAsync(int id, PrintLayoutCaller caller, PrintLayoutData data) =>
            PrintLayoutRepository.UpdateAsync(C, T, Log, id, caller, data, Ct);

        public Task<PrintLayoutWrite> DeleteAsync(int id, PrintLayoutCaller caller) => PrintLayoutRepository.DeleteAsync(C, T, Log, id, caller, Ct);

        public async Task<List<int>> VisibleAsync(PrintLayoutCaller caller) =>
            (await PrintLayoutRepository.ListAsync(C, T, caller, Ct)).Select(l => l.Id).ToList();

        public async Task<List<string>> LogActionsAsync(int actorId) => (await C.QueryAsync<string>(
            """SELECT "Action" FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @actorId ORDER BY "Id" """, new { actorId }, T)).ToList();
    }

    private static async Task WithTransactionAsync(Func<Ctx, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        async Task<int> NewUserAsync() => await connection.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = "print-" + Guid.NewGuid().ToString("N") }, transaction);

        // The ISBNs of the tests may exist in a filled database.
        await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."PrintLayoutIsbns" WHERE "Isbn13" = ANY(@Isbns)""",
            new { Isbns = new[] { Isbn1, Isbn2 } }, transaction);

        await test(new Ctx(connection, transaction, new PrintLayoutCaller(await NewUserAsync(), true), new PrintLayoutCaller(await NewUserAsync(), false),
            new PrintLayoutCaller(await NewUserAsync(), false)));

        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
    }

    private static PrintLayoutData Data(string state, params string[] isbns) =>
        new("Taschenausgabe", 1, 1312, 2, 50, 22.5m, true, "newLeftPage", false, true, isbns.Order().ToList(), state);

    [Fact]
    public Task Create_ShouldStoreEveryFieldAndBothIsbns_AndLog() => WithTransactionAsync(async x =>
    {
        var written = await x.CreateAsync(x.Maintainer, Data("active", Isbn1, Isbn2));

        written.Status.ShouldBe(PrintLayoutWriteStatus.Ok);
        var stored = (await PrintLayoutRepository.GetAsync(x.C, x.T, written.Layout!.Id, x.Ct))!;
        var expected = Data("active", Isbn1, Isbn2);
        stored.Data.Isbns.ShouldBe(expected.Isbns);
        (stored.Data with { Isbns = expected.Isbns }).ShouldBe(expected);
        stored.CreatedByUserId.ShouldBe(x.Maintainer.UserId);
        stored.RecordedPages.ShouldBe(0);
        (await x.LogActionsAsync(x.Maintainer.UserId!.Value)).ShouldBe([AdminLogActions.PrintLayoutCreated]);
    });

    [Fact]
    public Task IsbnOfAnotherEdition_ShouldBeRefused_AndNothingWritten() => WithTransactionAsync(async x =>
    {
        var first = (await x.CreateAsync(x.Maintainer, Data("active", Isbn1))).Layout!;
        var second = (await x.CreateAsync(x.Maintainer, Data("active", Isbn2))).Layout!;

        var create = await x.CreateAsync(x.Maintainer, Data("active", Isbn1));
        var update = await x.UpdateAsync(second.Id, x.Maintainer, Data("active", Isbn1, Isbn2) with { Name = "changed" });

        create.Status.ShouldBe(PrintLayoutWriteStatus.IsbnInUse);
        create.Conflict!.Isbn13.ShouldBe(Isbn1);
        create.Conflict.Other.Id.ShouldBe(first.Id);
        update.Status.ShouldBe(PrintLayoutWriteStatus.IsbnInUse);
        (await PrintLayoutRepository.GetAsync(x.C, x.T, second.Id, x.Ct))!.Data.Name.ShouldBe("Taschenausgabe");
        // its own ISBN is no conflict
        (await x.UpdateAsync(first.Id, x.Maintainer, Data("active", Isbn1))).Status.ShouldBe(PrintLayoutWriteStatus.Ok);
    });

    [Fact]
    public Task ProposedEditions_ShouldBeSeenByAuthorAndMaintainerOnly_AndNotLogged() => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Author, Data("proposed", Isbn1))).Layout!.Id;

        (await x.VisibleAsync(x.Author)).ShouldContain(id);
        (await x.VisibleAsync(x.Maintainer)).ShouldContain(id);
        (await x.VisibleAsync(x.Stranger)).ShouldNotContain(id);
        (await x.VisibleAsync(new PrintLayoutCaller(null, false))).ShouldNotContain(id);

        (await x.UpdateAsync(id, x.Stranger, Data("proposed"))).Status.ShouldBe(PrintLayoutWriteStatus.Forbidden);
        (await x.DeleteAsync(id, x.Stranger)).Status.ShouldBe(PrintLayoutWriteStatus.Forbidden);
        var updated = await x.UpdateAsync(id, x.Author, Data("active", Isbn2));
        updated.Layout!.Data.State.ShouldBe("proposed");
        updated.Layout.Data.Isbns.ShouldBe([Isbn2]);
        (await x.LogActionsAsync(x.Author.UserId!.Value)).ShouldBeEmpty();

        (await x.DeleteAsync(id, x.Author)).Status.ShouldBe(PrintLayoutWriteStatus.Ok);
        (await x.DeleteAsync(id, x.Author)).Status.ShouldBe(PrintLayoutWriteStatus.NotFound);
    });

    [Fact]
    public Task Delete_ShouldRemoveEverythingButTheAudit_AndLogTheAuthorAsTarget() => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Author, Data("proposed", Isbn1))).Layout!.Id;
        await x.C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."PrintLayoutPages" ("PrintLayoutId", "Page") VALUES (@id, 3);
            INSERT INTO "unshackled-word"."PrintLayoutColumns" VALUES (@id, 3, 1, 1001001, 1, 'Im');
            INSERT INTO "unshackled-word"."PrintLayoutBreaks" VALUES (@id, 1001003, 1, 2, 'Und');
            INSERT INTO "unshackled-word"."PrintLayoutProposals" ("PrintLayoutId", "Page", "Desired", "UserId") VALUES (@id, 3, '{}', @user);
            INSERT INTO "unshackled-word"."PrintLayoutAudit" ("PrintLayoutId", "Page", "Source") VALUES (@id, 3, 'edit');
            """, new { id, user = x.Author.UserId }, x.T);
        (await PrintLayoutRepository.GetAsync(x.C, x.T, id, x.Ct))!.RecordedPages.ShouldBe(1);

        (await x.DeleteAsync(id, x.Maintainer)).Status.ShouldBe(PrintLayoutWriteStatus.Ok);

        foreach (var table in new[] { "PrintLayoutIsbns", "PrintLayoutPages", "PrintLayoutColumns", "PrintLayoutBreaks", "PrintLayoutProposals" })
        {
            (await x.C.ExecuteScalarAsync<int>($"""SELECT count(*) FROM "unshackled-word"."{table}" WHERE "PrintLayoutId" = @id""", new { id }, x.T))
                .ShouldBe(0, table);
        }

        (await x.C.ExecuteScalarAsync<int>("""SELECT count(*) FROM "unshackled-word"."PrintLayoutAudit" WHERE "PrintLayoutId" = @id""", new { id }, x.T)).ShouldBe(1);
        (await x.C.ExecuteScalarAsync<int?>("""SELECT "TargetUserId" FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @user""",
            new { user = x.Maintainer.UserId }, x.T)).ShouldBe(x.Author.UserId);
    });

    [Theory]
    [InlineData(""" "LinesPerColumn" = 29 """, "PrintLayouts_LinesPerColumn_CK")]
    [InlineData(""" "ColumnWidthEm" = 44.1 """, "PrintLayouts_ColumnWidthEm_CK")]
    [InlineData(""" "ColumnsPerPage" = 3 """, "PrintLayouts_ColumnsPerPage_CK")]
    [InlineData(""" "LastPage" = 0 """, "PrintLayouts_Pages_CK")]
    [InlineData(""" "BookStart" = 'x' """, "PrintLayouts_BookStart_CK")]
    public Task Constraints_ShouldRefuseWhatTheServiceRefuses(string set, string constraint) => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Maintainer, Data("active"))).Layout!.Id;

        var error = await Should.ThrowAsync<PostgresException>(() =>
            x.C.ExecuteAsync($"""UPDATE "unshackled-word"."PrintLayouts" SET {set} WHERE "Id" = @id""", new { id }, x.T));

        error.ConstraintName.ShouldBe(constraint);
    });

    [Fact]
    public Task GetColumns_ShouldReadTheRecordedStartsInOrder() => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Maintainer, Data("active"))).Layout!.Id;
        await x.C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."PrintLayoutColumns" VALUES
                (@id, 4, 1, 1002003, 5, 'und'), (@id, 3, 2, 1001010, 2, 'Gott'), (@id, 3, 1, 1001001, 1, 'Im');
            """, new { id }, x.T);

        (await PrintLayoutRepository.GetColumnsAsync(x.C, x.T, id, x.Ct)).ShouldBe(
        [
            new RecordedColumn(3, 1, 1001001, 1, "Im"),
            new RecordedColumn(3, 2, 1001010, 2, "Gott"),
            new RecordedColumn(4, 1, 1002003, 5, "und"),
        ]);
    });

    [Fact]
    public Task TextReader_ShouldReadTheWordsInReadingOrder() => WithTransactionAsync(async x =>
    {
        // a book number no import uses, so the test also runs on a filled database
        await x.C.ExecuteAsync("""
            INSERT INTO "unshackled-word"."Elb1871Words" ("Id", "BibleBookId", "Chapter", "Verse", "HebRefId", "PositionInVerse", "WordInContext")
            VALUES (-3, 99, 1, 2, 99001002, 1, 'drei'), (-2, 99, 1, 1, 99001001, 2, 'zwei,'), (-1, 99, 1, 1, 99001001, 1, 'Eins')
            """, transaction: x.T);

        var words = (await PrintBibleTextReader.ReadAsync(x.C, x.T, x.Ct)).Where(w => w.HebRefId >= 99_000_000);

        words.ShouldBe([new PrintTextWord(99001001, 1, "Eins"), new PrintTextWord(99001001, 2, "zwei,"), new PrintTextWord(99001002, 1, "drei")]);
    });

    /// <summary>40 words in two verses that no import uses.</summary>
    private static readonly PrintBibleText PageText = PrintBibleText.Create(
        Enumerable.Range(0, 40).Select(i => new PrintTextWord(i < 20 ? 99001001 : 99001002, i % 20 + 1, "w" + i)));

    private static PrintPageColumnRequest Column(int column, int hebRefId, int position) => new() { Column = column, HebRefId = hebRefId, Position = position };

    private static Task<PrintPageWrite> SavePageAsync(Ctx x, int id, int page, PrintPageContent content) =>
        PrintLayoutRepository.ApplyPageAsync(x.C, x.T, id, page, (layout, recorded) => PrintPagePlanner.Save(PageText, layout, recorded, page, content),
            x.Maintainer.UserId!.Value, PrintLayoutAuditSources.Edit, x.Ct);

    private static async Task<PrintPageResponse> ReadPageAsync(Ctx x, int id, int page)
    {
        var recorded = new PrintRecorded(
            await PrintLayoutRepository.GetColumnsAsync(x.C, x.T, id, x.Ct),
            await PrintLayoutRepository.GetBreaksAsync(x.C, x.T, id, x.Ct),
            await PrintLayoutRepository.GetPagesAsync(x.C, x.T, id, x.Ct));

        return PrintPagePlanner.Describe(PageText, (await PrintLayoutRepository.GetAsync(x.C, x.T, id, x.Ct))!, recorded, page);
    }

    private static Task<int> AuditCountAsync(Ctx x, int id) =>
        x.C.ExecuteScalarAsync<int>("""SELECT count(*)::int4 FROM "unshackled-word"."PrintLayoutAudit" WHERE "PrintLayoutId" = @id""", new { id }, x.T);

    private static PrintPageContent FullPage() => new()
    {
        Columns = [Column(1, 99001001, 11), Column(2, 99001001, 16)],
        Breaks = [new() { HebRefId = 99001001, Position = 13 }, new() { HebRefId = 99001001, Position = 19, EmptyLinesBefore = 2 }],
        LineCount = 38,
        NextPage = new() { HebRefId = 99001002, Position = 4 },
    };

    private static PrintLayoutData PageData(int lastPage = 4, int columns = 2) =>
        Data("active") with { LastPage = lastPage, ColumnsPerPage = columns, BookStart = "continuous" };

    [Fact]
    public Task SavedPage_ShouldBeReadAsRecorded_WithOneAuditRow() => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Maintainer, PageData())).Layout!.Id;
        var before = (await PrintLayoutRepository.GetAsync(x.C, x.T, id, x.Ct))!.UpdatedAt;

        var write = await SavePageAsync(x, id, 2, FullPage());
        var page = await ReadPageAsync(x, id, 2);
        var again = await SavePageAsync(x, id, 2, FullPage());

        write.Refusal.ShouldBeNull();
        write.Changed.ShouldBeTrue();
        again.Changed.ShouldBeFalse();
        page.LineCount.ShouldBe(38);
        page.Columns.Select(c => (c.Position, c.Estimated)).ShouldBe([(11, false), (16, false)]);
        (page.NextPage!.HebRefId, page.NextPage.Position).ShouldBe((99001002, 4));
        page.Breaks.Select(b => (b.Position, b.EmptyLinesBefore)).ShouldBe([(13, 0), (19, 2)]);
        (await AuditCountAsync(x, id)).ShouldBe(1);
        (await ReadPageAsync(x, id, 2)).UpdatedAt.ShouldBe(page.UpdatedAt);
        // the next page got a row of its own, the edition a new time stamp
        (await ReadPageAsync(x, id, 3)).UpdatedAt.ShouldBe(page.UpdatedAt);
        var layout = (await PrintLayoutRepository.GetAsync(x.C, x.T, id, x.Ct))!;
        layout.RecordedPages.ShouldBe(2);
        layout.UpdatedAt.ShouldNotBe(before);
        (await x.C.ExecuteScalarAsync<string>(
            """SELECT "Source" || ' ' || ("Before"->>'lineCount' IS NULL)::text || ' ' || ("After"->>'lineCount') FROM "unshackled-word"."PrintLayoutAudit" WHERE "PrintLayoutId" = @id""",
            new { id }, x.T)).ShouldBe("edit true 38");
    });

    [Fact]
    public Task RefusedPage_ShouldWriteNothing() => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Maintainer, PageData())).Layout!.Id;

        var write = await SavePageAsync(x, id, 2, new PrintPageContent { Columns = [Column(1, 99001001, 16), Column(2, 99001001, 11)] });

        write.Refusal!.Problem!.Code.ShouldBe("columnOrder");
        (await PrintLayoutRepository.GetColumnsAsync(x.C, x.T, id, x.Ct)).ShouldBeEmpty();
        (await AuditCountAsync(x, id)).ShouldBe(0);
    });

    [Fact]
    public Task ClearedPage_ShouldLoseItsData_ButNotTheNextStart() => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Maintainer, PageData())).Layout!.Id;
        await SavePageAsync(x, id, 2, FullPage());

        var write = await PrintLayoutRepository.ApplyPageAsync(x.C, x.T, id, 2, (l, r) => PrintPagePlanner.Clear(PageText, l, r, 2),
            x.Maintainer.UserId!.Value, PrintLayoutAuditSources.Edit, x.Ct);

        write.Changed.ShouldBeTrue();
        (await PrintLayoutRepository.GetColumnsAsync(x.C, x.T, id, x.Ct)).Select(c => (c.Page, c.Column)).ShouldBe([(3, 1)]);
        (await PrintLayoutRepository.GetBreaksAsync(x.C, x.T, id, x.Ct)).ShouldBeEmpty();
        (await PrintLayoutRepository.GetPagesAsync(x.C, x.T, id, x.Ct)).Select(p => p.Page).ShouldBe([3]);
        (await AuditCountAsync(x, id)).ShouldBe(2);
    });

    [Theory]
    [InlineData(1, 2, 2)]
    [InlineData(4, 1, 1)]
    [InlineData(2, 2, 1)]
    public Task Shrinking_AwayFromRecordedPages_ShouldBeRefused(int lastPage, int columns, int pages) => WithTransactionAsync(async x =>
    {
        var id = (await x.CreateAsync(x.Maintainer, PageData())).Layout!.Id;
        await SavePageAsync(x, id, 2, FullPage());

        var write = await x.UpdateAsync(id, x.Maintainer, PageData(lastPage, columns));

        write.Status.ShouldBe(PrintLayoutWriteStatus.RecordedPagesOutside);
        write.PagesOutside.ShouldBe(pages);
        (await x.UpdateAsync(id, x.Maintainer, PageData(3))).Status.ShouldBe(PrintLayoutWriteStatus.Ok);
    });

    [Fact]
    public async Task InstanceMethods_ShouldCommit_AndRefuseATakenIsbn()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var ct = TestContext.Current.CancellationToken;
        var factory = new Factory(connectionString!);
        var repository = new PrintLayoutRepository(factory, new AdminLogRepository(factory));

        await using var connection = new NpgsqlConnection(connectionString);
        var user = await connection.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = "print-" + Guid.NewGuid().ToString("N") });
        // An author's proposed edition writes no admin log, so the row can be removed again.
        var caller = new PrintLayoutCaller(user, false);
        const string isbn = "9791090636071";
        var created = await repository.CreateAsync(caller, Data("proposed", isbn), ct);
        try
        {
            created.Status.ShouldBe(PrintLayoutWriteStatus.Ok);
            (await repository.GetAsync(created.Layout!.Id, ct))!.Data.Isbns.ShouldBe([isbn]);
            (await repository.CreateAsync(caller, Data("proposed", isbn), ct)).Status.ShouldBe(PrintLayoutWriteStatus.IsbnInUse);
        }
        finally
        {
            await repository.DeleteAsync(created.Layout!.Id, caller, ct);
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."Users" WHERE "Id" = @user""", new { user });
        }
    }

    private sealed class Factory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection DbConnection { get; set; } = new NpgsqlConnection(connectionString);

        public Task BulkInsertAsync<T>(string tableName, string[] columns, ICollection<T> dataList, Action<IBinaryImporter, T> mapping, CancellationToken token = default) =>
            throw new NotSupportedException();

        public IDbConnection CreateDbConnection() => new NpgsqlConnection(connectionString);

        public async Task<IDbConnection> CreateDbConnectionAsync(CancellationToken token = default)
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(token);
            return connection;
        }

        public void Dispose() => DbConnection.Dispose();

        public ValueTask DisposeAsync()
        {
            DbConnection.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
