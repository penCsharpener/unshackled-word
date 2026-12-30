using System.Data;
using Dapper;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Infrastructure.ColorLayers;

public sealed class ColorGroupRepository : IColorGroupRepository
{
    private readonly IDbConnectionFactory _factory;

    public ColorGroupRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<ColorGroupResponse>> ListAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, null, token);
    }

    public async Task<ColorGroupResponse?> GetAsync(int groupId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetAsync(connection, null, groupId, token);
    }

    public async Task<int> CreateAsync(int userId, string name, string? description, IReadOnlyList<string> keys, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var id = await CreateAsync(connection, transaction, userId, name, description, keys, token);
        transaction.Commit();

        return id;
    }

    public async Task<ColorWriteStatus> UpdateAsync(int userId, int groupId, string name, string? description, IReadOnlyList<string> keys,
        CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var status = await UpdateAsync(connection, transaction, userId, groupId, name, description, keys, token);
        transaction.Commit();

        return status;
    }

    public async Task<ColorWriteStatus> DeleteAsync(int groupId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var status = await DeleteAsync(connection, transaction, groupId, token);
        transaction.Commit();

        return status;
    }

    public static async Task<IReadOnlyList<ColorGroupResponse>> ListAsync(IDbConnection c, IDbTransaction? t, int? groupId,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT g."Id"
                                , g."Name"
                                , g."Description"
                                , (SELECT count(*)::int4 FROM "unshackled-word"."ColorWordGroupKeys" k WHERE k."GroupId" = g."Id") AS "KeyCount"
                                , (SELECT count(*)::int4 FROM "unshackled-word"."ColorBulkTagGroups" b WHERE b."GroupId" = g."Id") AS "RuleCount"
                           FROM "unshackled-word"."ColorWordGroups" g
                           WHERE 1=1
                               AND (@GroupId::int4 IS NULL OR g."Id" = @GroupId)
                           ORDER BY lower(g."Name"), g."Id"
                           """;

        return (await c.QueryAsync<ColorGroupResponse>(new CommandDefinition(sql, new { GroupId = groupId }, t, cancellationToken: token))).AsList();
    }

    public static async Task<ColorGroupResponse?> GetAsync(IDbConnection c, IDbTransaction? t, int groupId, CancellationToken token = default)
    {
        const string sql = """
                           SELECT k."StrongsKey"
                           FROM "unshackled-word"."ColorWordGroupKeys" k
                           WHERE 1=1
                               AND k."GroupId" = @GroupId
                           ORDER BY k."StrongsKey"
                           """;
        // the answer is public, so it names no hidden layer; "RuleCount" of the group counts their rules too
        const string layers = """
                              SELECT l."Id"
                                   , l."Name"
                                   , count(*)::int4 AS "RuleCount"
                              FROM "unshackled-word"."ColorBulkTagGroups" g
                                  JOIN "unshackled-word"."ColorBulkTags" b ON b."Id" = g."BulkTagId"
                                  JOIN "unshackled-word"."ColorLayers" l ON l."Id" = b."LayerId"
                              WHERE 1=1
                                  AND g."GroupId" = @GroupId
                                  AND l."HiddenAt" IS NULL
                              GROUP BY l."Id"
                                     , l."Name"
                              ORDER BY lower(l."Name"), l."Id"
                              """;

        if ((await ListAsync(c, t, groupId, token)).SingleOrDefault() is not { } group)
        {
            return null;
        }

        group.Keys = (await c.QueryAsync<string>(new CommandDefinition(sql, new { GroupId = groupId }, t, cancellationToken: token))).AsList();
        group.Layers = (await c.QueryAsync<ColorGroupLayerResponse>(new CommandDefinition(layers, new { GroupId = groupId }, t, cancellationToken: token))).AsList();

        return group;
    }

    public static async Task<int> CreateAsync(IDbConnection c, IDbTransaction t, int userId, string name, string? description,
        IReadOnlyList<string> keys, CancellationToken token = default)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."ColorWordGroups" ("CreatorUserId", "Name", "Description")
                           VALUES (@UserId, @Name, @Description)
                           RETURNING "Id"
                           """;

        var id = await c.QuerySingleAsync<int>(new CommandDefinition(sql, new { UserId = userId, Name = name, Description = description }, t,
            cancellationToken: token));
        await InsertKeysAsync(c, t, id, keys, token);

        return id;
    }

    public static async Task<ColorWriteStatus> UpdateAsync(IDbConnection c, IDbTransaction t, int userId, int groupId, string name, string? description,
        IReadOnlyList<string> keys, CancellationToken token = default)
    {
        const string update = """
                              UPDATE "unshackled-word"."ColorWordGroups"
                              SET "Name" = @Name
                                , "Description" = @Description
                                -- a change here keeps a later seed import from overwriting it
                                , "CreatorUserId" = COALESCE("CreatorUserId", @UserId)
                              WHERE 1=1
                                  AND "Id" = @GroupId
                              """;
        const string deleteKeys = """
                                  DELETE FROM "unshackled-word"."ColorWordGroupKeys"
                                  WHERE 1=1
                                      AND "GroupId" = @GroupId
                                  """;

        // the update locks the group row, so two writes cannot mix their keys
        var rows = await c.ExecuteAsync(new CommandDefinition(update, new { GroupId = groupId, Name = name, Description = description, UserId = userId }, t,
            cancellationToken: token));
        if (rows == 0)
        {
            return ColorWriteStatus.NotFound;
        }

        await c.ExecuteAsync(new CommandDefinition(deleteKeys, new { GroupId = groupId }, t, cancellationToken: token));
        await InsertKeysAsync(c, t, groupId, keys, token);

        return ColorWriteStatus.Ok;
    }

    public static async Task<ColorWriteStatus> DeleteAsync(IDbConnection c, IDbTransaction t, int groupId, CancellationToken token = default)
    {
        // the lock keeps a rule from taking the group between the count and the delete
        const string lockGroup = """
                                 SELECT g."Id"
                                 FROM "unshackled-word"."ColorWordGroups" g
                                 WHERE 1=1
                                     AND g."Id" = @GroupId
                                 FOR UPDATE
                                 """;
        const string delete = """
                              DELETE FROM "unshackled-word"."ColorWordGroups" g
                              WHERE 1=1
                                  AND g."Id" = @GroupId
                                  AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."ColorBulkTagGroups" b WHERE b."GroupId" = g."Id")
                              """;

        if (await c.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(lockGroup, new { GroupId = groupId }, t, cancellationToken: token)) is null)
        {
            return ColorWriteStatus.NotFound;
        }

        var rows = await c.ExecuteAsync(new CommandDefinition(delete, new { GroupId = groupId }, t, cancellationToken: token));

        return rows == 0 ? ColorWriteStatus.InUse : ColorWriteStatus.Ok;
    }

    private static Task InsertKeysAsync(IDbConnection c, IDbTransaction t, int groupId, IReadOnlyList<string> keys, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."ColorWordGroupKeys" ("GroupId", "StrongsKey")
                           SELECT @GroupId
                                , k
                           FROM unnest(@Keys) AS k
                           """;

        return c.ExecuteAsync(new CommandDefinition(sql, new { GroupId = groupId, Keys = keys.ToArray() }, t, cancellationToken: token));
    }
}
