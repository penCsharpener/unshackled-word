using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Reading;

namespace UnshackledWord.Infrastructure.Reading;

/// <summary>
/// Dapper access to <c>ReadingPasses</c> and <c>ReadingPassVerses</c> (roadmap 0038). The instance methods open a connection; the static ones run on
/// a given connection and transaction so the database tests can roll back.
/// </summary>
public sealed class ReadingRepository : IReadingRepository
{
    /// <summary>First key of the advisory lock that serializes pass changes per user (second key: user id).</summary>
    private const int LockNamespace = 38;

    private readonly IDbConnectionFactory _factory;

    public ReadingRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<ReadingChapter?> GetChapterAsync(int userId, int? passId, int fromHebRefId, int toHebRefId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetChapterAsync(connection, null, userId, passId, fromHebRefId, toHebRefId, token);
    }

    public async Task<ReadingMarkResult> MarkAsync(int userId, int? passId, IReadOnlyCollection<int> hebRefIds, bool read, string newPassPrefix, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await MarkAsync(connection, transaction, userId, passId, hebRefIds, read, newPassPrefix, token);
        transaction.Commit();

        return result;
    }

    public async Task<ReadingMarkResult> MarkRangeAsync(int userId, int? passId, int fromHebRefId, int toHebRefId, bool read, string newPassPrefix, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await MarkRangeAsync(connection, transaction, userId, passId, fromHebRefId, toHebRefId, read, newPassPrefix, token);
        transaction.Commit();

        return result;
    }

    public async Task<IReadOnlyList<ReadingPass>> ListPassesAsync(int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListPassesAsync(connection, null, userId, token);
    }

    public async Task<ReadingOverview?> GetOverviewAsync(int userId, int passId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetOverviewAsync(connection, null, userId, passId, token);
    }

    public async Task<ReadingPass> CreatePassAsync(int userId, string name, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var pass = await CreatePassAsync(connection, transaction, userId, name, token);
        transaction.Commit();

        return pass;
    }

    public async Task<ReadingPass?> UpdatePassAsync(int userId, int passId, ReadingPassChange change, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var pass = await UpdatePassAsync(connection, transaction, userId, passId, change, token);
        transaction.Commit();

        return pass;
    }

    public async Task<bool> DeletePassAsync(int userId, int passId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await DeletePassAsync(connection, null, userId, passId, token);
    }

    public static async Task<IReadOnlyList<ReadingPass>> ListPassesAsync(IDbConnection c, IDbTransaction? t, int userId, CancellationToken token = default) =>
        (await QueryPassesAsync(c, t, userId, null, token)).AsList();

    public static async Task<ReadingOverview?> GetOverviewAsync(IDbConnection c, IDbTransaction? t, int userId, int passId, CancellationToken token = default)
    {
        var pass = (await QueryPassesAsync(c, t, userId, passId, token)).FirstOrDefault();
        if (pass is null)
        {
            return null;
        }

        // The totals are the verses of Elb1871Verses, never the structure endpoint (it has other counts in 133 chapters).
        var chapters = await c.QueryAsync<ChapterCountRow>(new CommandDefinition(
            """
            SELECT v."HebRefId" / 1000000 AS "BookId",
                   v."HebRefId" / 1000 % 1000 AS "Chapter",
                   count(r."HebRefId")::int4 AS "Read",
                   count(*)::int4 AS "Total",
                   min(v."HebRefId" % 1000) AS "FirstVerse"
            FROM "unshackled-word"."Elb1871Verses" v
                LEFT JOIN "unshackled-word"."ReadingPassVerses" r ON r."PassId" = @PassId AND r."HebRefId" = v."HebRefId"
            GROUP BY 1, 2
            ORDER BY 1, 2
            """, new { PassId = passId }, t, cancellationToken: token));

        var last = await c.ExecuteScalarAsync<int?>(new CommandDefinition(
            """
            SELECT "HebRefId"
            FROM "unshackled-word"."ReadingPassVerses"
            WHERE "PassId" = @PassId
            ORDER BY "ReadAt" DESC, "HebRefId" DESC
            LIMIT 1
            """, new { PassId = passId }, t, cancellationToken: token));

        return new ReadingOverview(pass, [.. chapters.Select(r => new ReadingChapterCount(r.BookId, r.Chapter, r.Read, r.Total, r.FirstVerse))], last);
    }

    /// <summary>New read-through, active. Pass changes of one user are serialized by an advisory lock, so the unique index never has to refuse.</summary>
    public static async Task<ReadingPass> CreatePassAsync(IDbConnection c, IDbTransaction t, int userId, string name, CancellationToken token = default)
    {
        await LockUserAsync(c, t, userId, token);
        await DeactivateOthersAsync(c, t, userId, null, token);
        var id = await c.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            INSERT INTO "unshackled-word"."ReadingPasses" ("UserId", "Name", "IsActive")
            VALUES (@UserId, @Name, true)
            RETURNING "Id"
            """, new { UserId = userId, Name = name }, t, cancellationToken: token));

        return (await QueryPassesAsync(c, t, userId, id, token)).First();
    }

    public static async Task<ReadingPass?> UpdatePassAsync(IDbConnection c, IDbTransaction t, int userId, int passId, ReadingPassChange change, CancellationToken token = default)
    {
        await LockUserAsync(c, t, userId, token);
        var current = await c.QuerySingleOrDefaultAsync<PassRow?>(new CommandDefinition(
            """
            SELECT "Id", "Name", "FinishedAt" IS NOT NULL AS "Finished"
            FROM "unshackled-word"."ReadingPasses"
            WHERE "Id" = @PassId
              AND "UserId" = @UserId
            FOR NO KEY UPDATE
            """, new { PassId = passId, UserId = userId }, t, cancellationToken: token));
        if (current is null)
        {
            return null;
        }

        // Activating reopens a finished one, finishing deactivates, reopening alone leaves it inactive.
        var reopen = change.Active == true || change.Finished == false;
        if (change.Active == true)
        {
            await DeactivateOthersAsync(c, t, userId, passId, token);
        }

        await c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE "unshackled-word"."ReadingPasses"
            SET "Name"       = COALESCE(@Name, "Name"),
                "IsActive"   = CASE WHEN @Active THEN true WHEN @Finish THEN false ELSE "IsActive" END,
                "FinishedAt" = CASE WHEN @Finish THEN COALESCE("FinishedAt", now()) WHEN @Reopen THEN NULL ELSE "FinishedAt" END
            WHERE "Id" = @PassId
            """, new
            {
                PassId = passId,
                change.Name,
                Active = change.Active == true,
                Finish = change.Finished == true,
                Reopen = reopen,
            }, t, cancellationToken: token));

        return (await QueryPassesAsync(c, t, userId, passId, token)).First();
    }

    public static async Task<bool> DeletePassAsync(IDbConnection c, IDbTransaction? t, int userId, int passId, CancellationToken token = default) =>
        await c.ExecuteAsync(new CommandDefinition(
            """
            DELETE
            FROM "unshackled-word"."ReadingPasses"
            WHERE "Id" = @PassId
              AND "UserId" = @UserId
            """, new { PassId = passId, UserId = userId }, t, cancellationToken: token)) > 0;

    private static async Task<IEnumerable<ReadingPass>> QueryPassesAsync(IDbConnection c, IDbTransaction? t, int userId, int? passId, CancellationToken token) =>
        (await c.QueryAsync<PassCountRow>(new CommandDefinition(
            """
            SELECT p."Id", p."Name", p."IsActive", p."StartedAt", p."FinishedAt",
                   (SELECT count(*)::int4
                    FROM "unshackled-word"."ReadingPassVerses" r
                        JOIN "unshackled-word"."Elb1871Verses" v ON v."HebRefId" = r."HebRefId"
                    WHERE r."PassId" = p."Id") AS "ReadVerses",
                   (SELECT count(*)::int4 FROM "unshackled-word"."Elb1871Verses") AS "TotalVerses"
            FROM "unshackled-word"."ReadingPasses" p
            WHERE p."UserId" = @UserId
              AND (@PassId::int4 IS NULL OR p."Id" = @PassId)
            ORDER BY p."StartedAt", p."Id"
            """, new { UserId = userId, PassId = passId }, t, cancellationToken: token)))
        .Select(r => new ReadingPass(r.Id, r.Name, r.IsActive, r.StartedAt, r.FinishedAt, r.ReadVerses, r.TotalVerses));

    /// <summary>Serializes creating, activating and finishing read-throughs of one user (the lock ends with the transaction).</summary>
    private static Task LockUserAsync(IDbConnection c, IDbTransaction t, int userId, CancellationToken token) =>
        c.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(@Namespace, @UserId)", new { Namespace = LockNamespace, UserId = userId }, t, cancellationToken: token));

    private static Task DeactivateOthersAsync(IDbConnection c, IDbTransaction t, int userId, int? exceptPassId, CancellationToken token) =>
        c.ExecuteAsync(new CommandDefinition(
            """
            UPDATE "unshackled-word"."ReadingPasses"
            SET "IsActive" = false
            WHERE "UserId" = @UserId
              AND "IsActive"
              AND "Id" IS DISTINCT FROM @ExceptPassId
            """, new { UserId = userId, ExceptPassId = exceptPassId }, t, cancellationToken: token));

    public static async Task<ReadingChapter?> GetChapterAsync(IDbConnection c, IDbTransaction? t, int userId, int? passId, int fromHebRefId, int toHebRefId, CancellationToken token = default)
    {
        var pass = await FindPassAsync(c, t, userId, passId, token);
        if (pass is null)
        {
            return passId is null ? new ReadingChapter(null, null, []) : null;
        }

        var verses = await c.QueryAsync<int>(new CommandDefinition(
            """
            SELECT "HebRefId"
            FROM "unshackled-word"."ReadingPassVerses"
            WHERE "PassId" = @PassId
              AND "HebRefId" BETWEEN @From AND @To
            ORDER BY "HebRefId"
            """, new { PassId = pass.Id, From = fromHebRefId, To = toHebRefId }, t, cancellationToken: token));

        return new ReadingChapter(pass.Id, pass.Name, verses.AsList());
    }

    public static async Task<ReadingMarkResult> MarkRangeAsync(IDbConnection c, IDbTransaction t, int userId, int? passId, int fromHebRefId, int toHebRefId, bool read,
        string newPassPrefix, CancellationToken token = default)
    {
        var ids = (await c.QueryAsync<int>(new CommandDefinition(
            """
            SELECT "HebRefId"
            FROM "unshackled-word"."Elb1871Verses"
            WHERE "HebRefId" BETWEEN @From AND @To
            """, new { From = fromHebRefId, To = toHebRefId }, t, cancellationToken: token))).AsList();

        return ids.Count == 0
            ? ReadingMarkResult.Refused(ReadingStatus.UnknownVerse)
            : await MarkAsync(c, t, userId, passId, ids, read, newPassPrefix, token);
    }

    public static async Task<ReadingMarkResult> MarkAsync(IDbConnection c, IDbTransaction t, int userId, int? passId, IReadOnlyCollection<int> hebRefIds, bool read,
        string newPassPrefix, CancellationToken token = default)
    {
        var ids = hebRefIds.Distinct().ToArray();
        var known = await c.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            SELECT count(*)::int4
            FROM "unshackled-word"."Elb1871Verses"
            WHERE "HebRefId" = ANY (@Ids)
            """, new { Ids = ids }, t, cancellationToken: token));
        if (known != ids.Length)
        {
            return ReadingMarkResult.Refused(ReadingStatus.UnknownVerse);
        }

        var pass = await FindPassAsync(c, t, userId, passId, token, lockRow: true);
        if (pass is null && passId is not null)
        {
            return ReadingMarkResult.Refused(ReadingStatus.PassNotFound);
        }

        if (pass is { Finished: true })
        {
            return ReadingMarkResult.Refused(ReadingStatus.PassFinished);
        }

        if (pass is null && !read)
        {
            return new ReadingMarkResult(ReadingStatus.Ok, null, []);
        }

        var id = pass?.Id ?? await CreateActiveAsync(c, t, userId, newPassPrefix, token);
        var changed = await c.QueryAsync<int>(new CommandDefinition(read
            ? """
              INSERT INTO "unshackled-word"."ReadingPassVerses" ("PassId", "HebRefId")
              SELECT @PassId, v
              FROM unnest(@Ids) v
              ON CONFLICT DO NOTHING
              RETURNING "HebRefId"
              """
            : """
              DELETE
              FROM "unshackled-word"."ReadingPassVerses"
              WHERE "PassId" = @PassId
                AND "HebRefId" = ANY (@Ids)
              RETURNING "HebRefId"
              """, new { PassId = id, Ids = ids }, t, cancellationToken: token));

        return new ReadingMarkResult(ReadingStatus.Ok, id, changed.AsList());
    }

    /// <summary>The given read-through of the user, or the active one. The key share lock keeps it from being deleted while verses are written. It must not conflict with changing "IsActive" or "FinishedAt":
    /// a tick that waits for the pass lock of its user would otherwise deadlock with the activation that waits for this row.</summary>
    private static Task<PassRow?> FindPassAsync(IDbConnection c, IDbTransaction? t, int userId, int? passId, CancellationToken token, bool lockRow = false) =>
        c.QuerySingleOrDefaultAsync<PassRow?>(new CommandDefinition(
            $"""
            SELECT "Id", "Name", "FinishedAt" IS NOT NULL AS "Finished"
            FROM "unshackled-word"."ReadingPasses"
            WHERE "UserId" = @UserId
              AND CASE WHEN @PassId::int4 IS NULL THEN "IsActive" ELSE "Id" = @PassId END
            {(lockRow ? "FOR KEY SHARE" : "")}
            """, new { UserId = userId, PassId = passId }, t, cancellationToken: token));

    /// <summary>Two parallel first ticks: the unique index lets one insert win, the other waits for it and then reads the winner's row.</summary>
    private static async Task<int> CreateActiveAsync(IDbConnection c, IDbTransaction t, int userId, string prefix, CancellationToken token)
    {
        await LockUserAsync(c, t, userId, token);
        var created = await c.ExecuteScalarAsync<int?>(new CommandDefinition(
            """
            INSERT INTO "unshackled-word"."ReadingPasses" ("UserId", "Name", "IsActive")
            SELECT @UserId, @Prefix || ' ' || (count(*) + 1), true
            FROM "unshackled-word"."ReadingPasses"
            WHERE "UserId" = @UserId
            ON CONFLICT ("UserId") WHERE "IsActive" DO NOTHING
            RETURNING "Id"
            """, new { UserId = userId, Prefix = prefix }, t, cancellationToken: token));

        return created
               ?? (await FindPassAsync(c, t, userId, null, token, lockRow: true))?.Id
               ?? throw new InvalidOperationException("The active read-through disappeared while it was created.");
    }

    private sealed class PassCountRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
        public bool IsActive { get; init; }
        public DateTime StartedAt { get; init; }
        public DateTime? FinishedAt { get; init; }
        public int ReadVerses { get; init; }
        public int TotalVerses { get; init; }
    }

    private sealed class ChapterCountRow
    {
        public int BookId { get; init; }
        public int Chapter { get; init; }
        public int Read { get; init; }
        public int Total { get; init; }
        public int FirstVerse { get; init; }
    }

    private sealed class PassRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
        public bool Finished { get; init; }
    }
}
