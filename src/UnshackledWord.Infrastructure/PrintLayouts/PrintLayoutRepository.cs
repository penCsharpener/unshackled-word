using System.Data;
using System.Text.Json;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.Models.PrintLayouts;

namespace UnshackledWord.Infrastructure.PrintLayouts;

/// <summary>
/// Dapper access to <c>PrintLayouts</c>, <c>PrintLayoutIsbns</c> (roadmap 0040.8, migration 0076) and the recorded pages (0040.10, 0040.11). The instance methods open a connection and a
/// transaction; the static ones run on a given connection and transaction so the database tests can roll back.
/// </summary>
public sealed partial class PrintLayoutRepository : IPrintLayoutRepository
{
    private const string Select = """
                                  SELECT l."Id"
                                       , l."Name"
                                       , l."FirstPage"
                                       , l."LastPage"
                                       , l."ColumnsPerPage"
                                       , l."LinesPerColumn"
                                       , l."ColumnWidthEm"
                                       , l."VersePerLine"
                                       , l."BookStart"
                                       , l."EvenPagesLeft"
                                       , l."OpenEstimatedPages"
                                       , l."ChapterInMargin"
                                       , l."IndentParagraphs"
                                       , l."VersePerLineChapters"
                                       , l."State"
                                       , l."CreatedByUserId"
                                       , l."UpdatedAt"
                                       , l."RejectReason"
                                       , ARRAY(SELECT i."Isbn13"::text
                                               FROM "unshackled-word"."PrintLayoutIsbns" i
                                               WHERE i."PrintLayoutId" = l."Id"
                                               ORDER BY i."Isbn13") AS "Isbns"
                                       , (SELECT count(*)::int4
                                          FROM "unshackled-word"."PrintLayoutPages" p
                                          WHERE p."PrintLayoutId" = l."Id") AS "RecordedPages"
                                  FROM "unshackled-word"."PrintLayouts" l
                                  """;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IDbConnectionFactory _factory;
    private readonly IAdminLogRepository _adminLog;

    public PrintLayoutRepository(IDbConnectionFactory factory, IAdminLogRepository adminLog)
    {
        _factory = factory;
        _adminLog = adminLog;
    }

    public async Task<IReadOnlyList<PrintLayout>> ListAsync(PrintLayoutCaller caller, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, caller, token);
    }

    public async Task<PrintLayout?> GetAsync(int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetAsync(connection, null, id, token);
    }

    public async Task<IReadOnlyList<RecordedColumn>> GetColumnsAsync(int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetColumnsAsync(connection, null, id, token);
    }

    public Task<PrintLayoutWrite> CreateAsync(PrintLayoutCaller caller, PrintLayoutData data, CancellationToken token = default) =>
        WriteAsync(null, caller, data, (c, t) => CreateAsync(c, t, _adminLog, caller, data, token), token);

    public Task<PrintLayoutWrite> UpdateAsync(int id, PrintLayoutCaller caller, PrintLayoutData data, CancellationToken token = default) =>
        WriteAsync(id, caller, data, (c, t) => UpdateAsync(c, t, _adminLog, id, caller, data, token), token);

    public async Task<PrintLayoutWrite> DeleteAsync(int id, PrintLayoutCaller caller, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await DeleteAsync(connection, transaction, _adminLog, id, caller, token);
        transaction.Commit();

        return result;
    }

    private async Task<PrintLayoutWrite> WriteAsync(int? id, PrintLayoutCaller caller, PrintLayoutData data,
        Func<IDbConnection, IDbTransaction, Task<PrintLayoutWrite>> write, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        try
        {
            using var transaction = connection.BeginTransaction();
            var result = await write(connection, transaction);
            transaction.Commit();

            return result;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == "PrintLayoutIsbns_Isbn13_UX")
        {
            // Another request took the ISBN after the check; the transaction is rolled back, so look it up again.
            if (await FindConflictAsync(connection, null, id, data.Isbns, token) is { } conflict)
            {
                return new PrintLayoutWrite(PrintLayoutWriteStatus.IsbnInUse, Conflict: conflict);
            }

            throw;
        }
    }

    public static async Task<IReadOnlyList<PrintLayout>> ListAsync(IDbConnection connection, IDbTransaction? transaction, PrintLayoutCaller caller,
        CancellationToken token = default)
    {
        // The same rule as PrintLayoutCaller.CanSee.
        const string sql = $"""
                            {Select}
                            WHERE 1=1
                                AND (@IsMaintainer
                                     OR l."State" = 'active'
                                     OR l."CreatedByUserId" = @UserId::int4)
                            ORDER BY l."Name", l."Id"
                            """;

        var rows = await connection.QueryAsync<LayoutRow>(new CommandDefinition(sql, new { caller.IsMaintainer, caller.UserId }, transaction,
            cancellationToken: token));

        return rows.Select(r => r.ToLayout()).ToList();
    }

    public static async Task<PrintLayout?> GetAsync(IDbConnection connection, IDbTransaction? transaction, int id, CancellationToken token = default,
        bool forUpdate = false)
    {
        var sql = $"""
                   {Select}
                   WHERE 1=1
                       AND l."Id" = @Id
                   {(forUpdate ? "FOR UPDATE OF l" : string.Empty)}
                   """;

        var row = await connection.QuerySingleOrDefaultAsync<LayoutRow>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return row?.ToLayout();
    }

    public static async Task<IReadOnlyList<RecordedColumn>> GetColumnsAsync(IDbConnection connection, IDbTransaction? transaction, int id,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT c."Page"
                                , c."Column"::int4 AS "Column"
                                , c."StartHebRefId" AS "HebRefId"
                                , c."StartPosition" AS "Position"
                                , c."QuotedWord"
                           FROM "unshackled-word"."PrintLayoutColumns" c
                           WHERE 1=1
                               AND c."PrintLayoutId" = @Id
                           ORDER BY c."Page", c."Column"
                           """;

        var rows = await connection.QueryAsync<RecordedColumn>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return rows.AsList();
    }

    public static async Task<PrintLayoutWrite> CreateAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        PrintLayoutCaller caller, PrintLayoutData data, CancellationToken token = default)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."PrintLayouts"
                               ("Name", "FirstPage", "LastPage", "ColumnsPerPage", "LinesPerColumn", "ColumnWidthEm", "VersePerLine", "BookStart",
                                "EvenPagesLeft", "OpenEstimatedPages", "ChapterInMargin", "IndentParagraphs", "VersePerLineChapters", "State",
                                "CreatedByUserId", "SettingsByUserId")
                           VALUES
                               (@Name, @FirstPage, @LastPage, @ColumnsPerPage, @LinesPerColumn, @ColumnWidthEm, @VersePerLine, @BookStart,
                                @EvenPagesLeft, @OpenEstimatedPages, @ChapterInMargin, @IndentParagraphs, @VersePerLineChapters, @State,
                                @UserId, @UserId)
                           RETURNING "Id"
                           """;

        var userId = caller.UserId ?? throw new InvalidOperationException("Creating an edition needs a signed-in user.");

        if (!caller.IsMaintainer && await CountProposedAsync(connection, transaction, userId, token) >= PrintLayoutRules.MaxProposedLayouts)
        {
            return new PrintLayoutWrite(PrintLayoutWriteStatus.TooManyProposed);
        }

        if (await FindConflictAsync(connection, transaction, null, data.Isbns, token) is { } conflict)
        {
            return new PrintLayoutWrite(PrintLayoutWriteStatus.IsbnInUse, Conflict: conflict);
        }

        var parameters = new DynamicParameters(Fields(data));
        parameters.Add("State", data.State);
        parameters.Add("UserId", userId);

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, parameters, transaction, cancellationToken: token));
        await InsertIsbnsAsync(connection, transaction, id, data.Isbns, false, token);

        var created = (await GetAsync(connection, transaction, id, token))!;
        await LogAsync(adminLog, transaction, caller, AdminLogActions.PrintLayoutCreated, id, null, created, token);

        return new PrintLayoutWrite(PrintLayoutWriteStatus.Ok, created);
    }

    public static async Task<PrintLayoutWrite> UpdateAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog, int id,
        PrintLayoutCaller caller, PrintLayoutData data, CancellationToken token = default)
    {
        const string update = """
                              UPDATE "unshackled-word"."PrintLayouts" l
                              SET "Name" = @Name
                                , "FirstPage" = @FirstPage
                                , "LastPage" = @LastPage
                                , "ColumnsPerPage" = @ColumnsPerPage
                                , "LinesPerColumn" = @LinesPerColumn
                                , "ColumnWidthEm" = @ColumnWidthEm
                                , "VersePerLine" = @VersePerLine
                                , "BookStart" = @BookStart
                                , "EvenPagesLeft" = @EvenPagesLeft
                                , "OpenEstimatedPages" = @OpenEstimatedPages
                                , "ChapterInMargin" = @ChapterInMargin
                                , "IndentParagraphs" = @IndentParagraphs
                                , "VersePerLineChapters" = @VersePerLineChapters
                                , "UpdatedAt" = now()
                                , "SettingsByUserId" = @UserId::int4
                              WHERE 1=1
                                  AND l."Id" = @Id
                              """;

        const string deleteIsbns = """
                                   DELETE FROM "unshackled-word"."PrintLayoutIsbns" i
                                   WHERE 1=1
                                       AND i."PrintLayoutId" = @Id
                                   """;

        var before = await GetAsync(connection, transaction, id, token, forUpdate: true);
        if (before is null) return new PrintLayoutWrite(PrintLayoutWriteStatus.NotFound);
        if (!caller.CanChange(before)) return new PrintLayoutWrite(PrintLayoutWriteStatus.Forbidden);

        var rejected = before.Data.State == PrintLayoutStates.Rejected;
        if (!rejected && await FindConflictAsync(connection, transaction, id, data.Isbns, token) is { } conflict)
        {
            return new PrintLayoutWrite(PrintLayoutWriteStatus.IsbnInUse, Conflict: conflict);
        }

        var parameters = new DynamicParameters(Fields(data));
        parameters.Add("Id", id);
        parameters.Add("UserId", caller.UserId);

        var outside = await CountPagesOutsideAsync(connection, transaction, id, before.Data, data, token);
        if (outside > 0) return new PrintLayoutWrite(PrintLayoutWriteStatus.RecordedPagesOutside, PagesOutside: outside);

        await connection.ExecuteAsync(new CommandDefinition(update, parameters, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(deleteIsbns, new { Id = id }, transaction, cancellationToken: token));
        await InsertIsbnsAsync(connection, transaction, id, data.Isbns, rejected, token);

        var after = (await GetAsync(connection, transaction, id, token))!;
        await LogAsync(adminLog, transaction, caller, AdminLogActions.PrintLayoutUpdated, id, before, after, token);

        return new PrintLayoutWrite(PrintLayoutWriteStatus.Ok, after);
    }

    public static async Task<PrintLayoutWrite> DeleteAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog, int id,
        PrintLayoutCaller caller, CancellationToken token = default)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."PrintLayouts" l
                           WHERE 1=1
                               AND l."Id" = @Id
                           """;

        // Only active editions are part of the seed; an import must not create this one again.
        const string remember = """
                                INSERT INTO "unshackled-word"."PrintLayoutDeletedEditions" ("SeedKey", "Isbns")
                                SELECT l."SeedKey", @Isbns
                                FROM "unshackled-word"."PrintLayouts" l
                                WHERE 1=1
                                    AND l."Id" = @Id
                                ON CONFLICT ("SeedKey") DO UPDATE
                                    SET "Isbns" = EXCLUDED."Isbns"
                                      , "DeletedAt" = EXCLUDED."DeletedAt"
                                """;

        var before = await GetAsync(connection, transaction, id, token, forUpdate: true);
        if (before is null) return new PrintLayoutWrite(PrintLayoutWriteStatus.NotFound);
        if (!caller.CanChange(before)) return new PrintLayoutWrite(PrintLayoutWriteStatus.Forbidden);

        if (before.Data.State == PrintLayoutStates.Active)
        {
            await connection.ExecuteAsync(new CommandDefinition(remember, new { Id = id, Isbns = before.Data.Isbns.ToArray() }, transaction,
                cancellationToken: token));
        }

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));
        await LogAsync(adminLog, transaction, caller, AdminLogActions.PrintLayoutDeleted, id, before, null, token);

        return new PrintLayoutWrite(PrintLayoutWriteStatus.Ok, before);
    }

    private static object Fields(PrintLayoutData data) => new
    {
        data.Name,
        data.FirstPage,
        data.LastPage,
        data.ColumnsPerPage,
        data.LinesPerColumn,
        data.ColumnWidthEm,
        data.VersePerLine,
        data.BookStart,
        data.EvenPagesLeft,
        data.OpenEstimatedPages,
        data.ChapterInMargin,
        data.IndentParagraphs,
        data.VersePerLineChapters,
    };

    private static async Task<PrintLayoutIsbnConflict?> FindConflictAsync(IDbConnection connection, IDbTransaction? transaction, int? ownId,
        IReadOnlyList<string> isbns, CancellationToken token)
    {
        const string sql = """
                           SELECT i."Isbn13"::text AS "Isbn13"
                                , i."PrintLayoutId"
                           FROM "unshackled-word"."PrintLayoutIsbns" i
                           WHERE 1=1
                               AND i."Isbn13" = ANY(@Isbns)
                               AND i."PrintLayoutId" IS DISTINCT FROM @OwnId::int4
                               AND NOT i."Rejected"
                           ORDER BY i."Isbn13"
                           LIMIT 1
                           """;

        if (isbns.Count == 0) return null;

        var taken = await connection.QuerySingleOrDefaultAsync<(string Isbn13, int PrintLayoutId)?>(new CommandDefinition(sql,
            new { Isbns = isbns.ToArray(), OwnId = ownId }, transaction, cancellationToken: token));
        if (taken is not { } row) return null;

        var other = await GetAsync(connection, transaction, row.PrintLayoutId, token);

        return other is null ? null : new PrintLayoutIsbnConflict(row.Isbn13, other);
    }

    /// <summary>In sorted order, so that two writers of the same ISBNs wait for each other instead of deadlocking.</summary>
    private static async Task InsertIsbnsAsync(IDbConnection connection, IDbTransaction transaction, int id, IReadOnlyList<string> isbns,
        bool rejected, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."PrintLayoutIsbns" ("Isbn13", "PrintLayoutId", "Rejected")
                           SELECT u."Isbn13", @Id, @Rejected
                           FROM unnest(@Isbns) AS u("Isbn13")
                           ORDER BY u."Isbn13"
                           """;

        if (isbns.Count == 0) return;

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id, Isbns = isbns.ToArray(), Rejected = rejected }, transaction, cancellationToken: token));
    }

    /// <summary>Only maintainer writes are logged; an author's own proposed edition is no admin action.</summary>
    private static async Task LogAsync(IAdminLogRepository adminLog, IDbTransaction transaction, PrintLayoutCaller caller, string action, int id,
        PrintLayout? before, PrintLayout? after, CancellationToken token)
    {
        if (!caller.IsMaintainer || caller.UserId is not { } actor) return;

        var author = (before ?? after)!.CreatedByUserId;
        var details = JsonSerializer.Serialize(new { printLayoutId = id, before = before?.Data, after = after?.Data }, Json);

        await adminLog.AppendAsync(new AdminLogEntry(actor, action, author == actor ? null : author, DetailsJson: details), transaction, token);
    }

    private sealed class LayoutRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = default!;
        public int FirstPage { get; init; }
        public int LastPage { get; init; }
        public short ColumnsPerPage { get; init; }
        public short LinesPerColumn { get; init; }
        public decimal ColumnWidthEm { get; init; }
        public bool VersePerLine { get; init; }
        public string BookStart { get; init; } = default!;
        public bool EvenPagesLeft { get; init; }
        public bool OpenEstimatedPages { get; init; }
        public bool ChapterInMargin { get; init; }
        public bool IndentParagraphs { get; init; }
        public string VersePerLineChapters { get; init; } = default!;
        public string State { get; init; } = default!;
        public int? CreatedByUserId { get; init; }
        public DateTime UpdatedAt { get; init; }
        public string? RejectReason { get; init; }
        public string[] Isbns { get; init; } = [];
        public int RecordedPages { get; init; }

        public PrintLayout ToLayout() => new(
            Id,
            new PrintLayoutData(Name, FirstPage, LastPage, ColumnsPerPage, LinesPerColumn, ColumnWidthEm, VersePerLine, BookStart, EvenPagesLeft,
                OpenEstimatedPages, Isbns, State, ChapterInMargin, IndentParagraphs, VersePerLineChapters),
            CreatedByUserId,
            RecordedPages,
            new DateTimeOffset(DateTime.SpecifyKind(UpdatedAt, DateTimeKind.Utc)),
            RejectReason);
    }
}
