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

    /// <summary>The given read-through of the user, or the active one. The lock keeps it from being finished or deleted while verses are written.</summary>
    private static Task<PassRow?> FindPassAsync(IDbConnection c, IDbTransaction? t, int userId, int? passId, CancellationToken token, bool lockRow = false) =>
        c.QuerySingleOrDefaultAsync<PassRow?>(new CommandDefinition(
            $"""
            SELECT "Id", "Name", "FinishedAt" IS NOT NULL AS "Finished"
            FROM "unshackled-word"."ReadingPasses"
            WHERE "UserId" = @UserId
              AND CASE WHEN @PassId::int4 IS NULL THEN "IsActive" ELSE "Id" = @PassId END
            {(lockRow ? "FOR SHARE" : "")}
            """, new { UserId = userId, PassId = passId }, t, cancellationToken: token));

    /// <summary>Two parallel first ticks: the unique index lets one insert win, the other waits for it and then reads the winner's row.</summary>
    private static async Task<int> CreateActiveAsync(IDbConnection c, IDbTransaction t, int userId, string prefix, CancellationToken token)
    {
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

    private sealed class PassRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = "";
        public bool Finished { get; init; }
    }
}
