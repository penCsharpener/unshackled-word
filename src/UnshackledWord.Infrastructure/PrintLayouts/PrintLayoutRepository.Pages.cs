using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Features.PrintLayouts;

namespace UnshackledWord.Infrastructure.PrintLayouts;

/// <summary>The recorded pages: <c>PrintLayoutPages</c>, <c>PrintLayoutColumns</c>, <c>PrintLayoutBreaks</c>, <c>PrintLayoutAudit</c>.</summary>
public sealed partial class PrintLayoutRepository
{
    public async Task<IReadOnlyList<RecordedBreak>> GetBreaksAsync(int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetBreaksAsync(connection, null, id, token);
    }

    public async Task<IReadOnlyList<RecordedPage>> GetPagesAsync(int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetPagesAsync(connection, null, id, token);
    }

    public async Task<PrintPageWrite> ApplyPageAsync(int id, int page, Func<PrintLayout, PrintRecorded, PrintPagePlan> plan, int userId, string source,
        CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await ApplyPageAsync(connection, transaction, id, page, plan, userId, source, token);
        transaction.Commit();

        return result;
    }

    public static async Task<IReadOnlyList<RecordedBreak>> GetBreaksAsync(IDbConnection connection, IDbTransaction? transaction, int id,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT b."HebRefId"
                                , b."Position"
                                , b."EmptyLinesBefore"::int4 AS "EmptyLinesBefore"
                                , b."QuotedWord"
                           FROM "unshackled-word"."PrintLayoutBreaks" b
                           WHERE 1=1
                               AND b."PrintLayoutId" = @Id
                           ORDER BY b."HebRefId", b."Position"
                           """;

        var rows = await connection.QueryAsync<RecordedBreak>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return rows.AsList();
    }

    public static async Task<IReadOnlyList<RecordedPage>> GetPagesAsync(IDbConnection connection, IDbTransaction? transaction, int id,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT p."Page"
                                , p."LineCount"::int4 AS "LineCount"
                                , p."UpdatedAt"
                           FROM "unshackled-word"."PrintLayoutPages" p
                           WHERE 1=1
                               AND p."PrintLayoutId" = @Id
                           ORDER BY p."Page"
                           """;

        var rows = await connection.QueryAsync<PageRow>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return rows.Select(r => new RecordedPage(r.Page, r.LineCount, new DateTimeOffset(DateTime.SpecifyKind(r.UpdatedAt, DateTimeKind.Utc)))).ToList();
    }

    public static async Task<PrintPageWrite> ApplyPageAsync(IDbConnection connection, IDbTransaction transaction, int id, int page,
        Func<PrintLayout, PrintRecorded, PrintPagePlan> plan, int userId, string source, CancellationToken token = default)
    {
        // The lock on the edition serialises page writes and changes of the edition, so the order check holds.
        var layout = await GetAsync(connection, transaction, id, token, forUpdate: true);
        if (layout is null)
        {
            return new PrintPageWrite(new PrintPagePlan(PrintLayoutStatus.NotFound,
                new() { Code = PrintLayoutErrorCodes.NotFound, Message = "The edition does not exist." }));
        }

        var recorded = new PrintRecorded(
            await GetColumnsAsync(connection, transaction, id, token),
            await GetBreaksAsync(connection, transaction, id, token),
            await GetPagesAsync(connection, transaction, id, token));

        var planned = plan(layout, recorded);
        if (planned.Status != PrintLayoutStatus.Ok) return new PrintPageWrite(planned);

        var before = JsonSerializer.Serialize(planned.Before, Json);
        var after = JsonSerializer.Serialize(planned.After, Json);
        if (before == after) return new PrintPageWrite();

        await WritePageAsync(connection, transaction, id, page, planned, userId, token);

        const string audit = """
                             INSERT INTO "unshackled-word"."PrintLayoutAudit" ("PrintLayoutId", "Page", "Before", "After", "UserId", "At", "Source")
                             VALUES (@Id, @Page, CAST(@Before AS jsonb), CAST(@After AS jsonb), @UserId, now(), @Source)
                             """;
        await connection.ExecuteAsync(new CommandDefinition(audit, new { Id = id, Page = page, Before = before, After = after, UserId = userId, Source = source },
            transaction, cancellationToken: token));

        return new PrintPageWrite(Changed: true);
    }

    private static async Task WritePageAsync(IDbConnection connection, IDbTransaction transaction, int id, int page, PrintPagePlan plan, int userId,
        CancellationToken token)
    {
        const string deleteColumns = """
                                     DELETE FROM "unshackled-word"."PrintLayoutColumns" c
                                     WHERE 1=1
                                         AND c."PrintLayoutId" = @Id
                                         AND (c."Page" = @Page OR (@WithNext AND c."Page" = @Page + 1 AND c."Column" = 1))
                                     """;

        const string insertColumn = """
                                    INSERT INTO "unshackled-word"."PrintLayoutColumns"
                                        ("PrintLayoutId", "Page", "Column", "StartHebRefId", "StartPosition", "QuotedWord")
                                    VALUES (@Id, @Page, @Column, @HebRefId, @Position, @QuotedWord)
                                    """;

        const string deleteBreak = """
                                   DELETE FROM "unshackled-word"."PrintLayoutBreaks" b
                                   WHERE 1=1
                                       AND b."PrintLayoutId" = @Id
                                       AND b."HebRefId" = @HebRefId
                                       AND b."Position" = @Position
                                   """;

        const string insertBreak = """
                                   INSERT INTO "unshackled-word"."PrintLayoutBreaks" ("PrintLayoutId", "HebRefId", "Position", "EmptyLinesBefore", "QuotedWord")
                                   VALUES (@Id, @HebRefId, @Position, @EmptyLinesBefore, @QuotedWord)
                                   """;

        const string deletePage = """
                                  DELETE FROM "unshackled-word"."PrintLayoutPages" p
                                  WHERE 1=1
                                      AND p."PrintLayoutId" = @Id
                                      AND p."Page" = @Page
                                  """;

        const string upsertPage = """
                                  INSERT INTO "unshackled-word"."PrintLayoutPages" ("PrintLayoutId", "Page", "LineCount", "UpdatedAt", "UpdatedByUserId")
                                  VALUES (@Id, @Page, @LineCount, @At, @UserId)
                                  ON CONFLICT ("PrintLayoutId", "Page") DO UPDATE
                                      SET "LineCount" = EXCLUDED."LineCount"
                                        , "UpdatedAt" = EXCLUDED."UpdatedAt"
                                        , "UpdatedByUserId" = EXCLUDED."UpdatedByUserId"
                                  """;

        // A page cleared here stays empty in a seed import until it is recorded again.
        const string rememberCleared = """
                                       INSERT INTO "unshackled-word"."PrintLayoutClearedPages" ("PrintLayoutId", "Page")
                                       VALUES (@Id, @Page)
                                       ON CONFLICT ("PrintLayoutId", "Page") DO NOTHING
                                       """;

        const string forgetCleared = """
                                     DELETE FROM "unshackled-word"."PrintLayoutClearedPages" p
                                     WHERE 1=1
                                         AND p."PrintLayoutId" = @Id
                                         AND p."Page" = @Page
                                     """;

        // The next page keeps its line count.
        const string touchPage = """
                                 INSERT INTO "unshackled-word"."PrintLayoutPages" ("PrintLayoutId", "Page", "UpdatedAt", "UpdatedByUserId")
                                 VALUES (@Id, @Page, @At, @UserId)
                                 ON CONFLICT ("PrintLayoutId", "Page") DO UPDATE
                                     SET "UpdatedAt" = EXCLUDED."UpdatedAt"
                                       , "UpdatedByUserId" = EXCLUDED."UpdatedByUserId"
                                 """;

        const string touchEdition = """
                                    UPDATE "unshackled-word"."PrintLayouts" l
                                    SET "UpdatedAt" = clock_timestamp()
                                    WHERE 1=1
                                        AND l."Id" = @Id
                                    RETURNING l."UpdatedAt"
                                    """;

        Task<int> ExecuteAsync(string sql, object parameters) =>
            connection.ExecuteAsync(new CommandDefinition(sql, parameters, transaction, cancellationToken: token));

        var before = plan.Before!;
        var after = plan.After!;
        var nextChanged = before.NextPage != after.NextPage;
        var at = await connection.ExecuteScalarAsync<DateTime>(new CommandDefinition(touchEdition, new { Id = id }, transaction, cancellationToken: token));

        await ExecuteAsync(deleteColumns, new { Id = id, Page = page, WithNext = nextChanged });
        var columns = nextChanged && after.NextPage is { } next ? after.Columns.Append(next) : after.Columns;
        foreach (var column in columns)
        {
            await ExecuteAsync(insertColumn, new { Id = id, column.Page, column.Column, column.HebRefId, column.Position, column.QuotedWord });
        }

        foreach (var item in before.Breaks)
        {
            await ExecuteAsync(deleteBreak, new { Id = id, item.HebRefId, item.Position });
        }

        foreach (var item in after.Breaks)
        {
            await ExecuteAsync(insertBreak, new { Id = id, item.HebRefId, item.Position, item.EmptyLinesBefore, item.QuotedWord });
        }

        if (plan.HasData)
        {
            await ExecuteAsync(upsertPage, new { Id = id, Page = page, after.LineCount, At = at, UserId = userId });
            await ExecuteAsync(forgetCleared, new { Id = id, Page = page });
        }
        else
        {
            await ExecuteAsync(deletePage, new { Id = id, Page = page });
            await ExecuteAsync(rememberCleared, new { Id = id, Page = page });
        }

        if (nextChanged)
        {
            await ExecuteAsync(touchPage, new { Id = id, Page = page + 1, At = at, UserId = userId });
            await ExecuteAsync(forgetCleared, new { Id = id, Page = page + 1 });
        }
    }

    /// <summary>Recorded pages inside the old settings that the new ones have no place for.</summary>
    private static async Task<int> CountPagesOutsideAsync(IDbConnection connection, IDbTransaction transaction, int id, PrintLayoutData before,
        PrintLayoutData after, CancellationToken token)
    {
        const string sql = """
                           SELECT count(*)::int4
                           FROM (
                               SELECT p."Page"
                               FROM "unshackled-word"."PrintLayoutPages" p
                               WHERE 1=1
                                   AND p."PrintLayoutId" = @Id
                                   AND p."Page" BETWEEN @OldFirst AND @OldLast
                                   AND (p."Page" NOT BETWEEN @First AND @Last OR (p."LineCount" > @Lines AND p."LineCount" <= @OldLines))
                               UNION
                               SELECT c."Page"
                               FROM "unshackled-word"."PrintLayoutColumns" c
                               WHERE 1=1
                                   AND c."PrintLayoutId" = @Id
                                   AND c."Page" BETWEEN @OldFirst AND @OldLast
                                   AND c."Column" <= @OldColumns
                                   AND (c."Page" NOT BETWEEN @First AND @Last OR c."Column" > @Columns)
                           ) outside
                           """;

        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, new
        {
            Id = id,
            OldFirst = before.FirstPage,
            OldLast = before.LastPage,
            OldColumns = before.ColumnsPerPage,
            First = after.FirstPage,
            Last = after.LastPage,
            Columns = after.ColumnsPerPage,
            OldLines = before.LinesPerColumn,
            Lines = after.LinesPerColumn,
        }, transaction, cancellationToken: token));
    }

    private sealed class PageRow
    {
        public int Page { get; init; }
        public int? LineCount { get; init; }
        public DateTime UpdatedAt { get; init; }
    }
}
