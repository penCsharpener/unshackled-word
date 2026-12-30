using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.ColorLayers;

namespace UnshackledWord.Infrastructure.ColorLayers;

/// <summary>See <see cref="IColorBulkTagRepository"/>. The static methods run on the given connection and transaction.</summary>
public sealed class ColorBulkTagRepository : IColorBulkTagRepository
{
    private readonly IDbConnectionFactory _factory;

    public ColorBulkTagRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<ColorBulkTagRecord>> ListAsync(int layerId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, layerId, token);
    }

    public Task<ColorWriteResult> CreateAsync(int userId, int layerId, ColorBulkTagValues tag, IReadOnlyList<ColorExceptionRow> exceptions,
        CancellationToken token = default) =>
        WriteAsync((c, t) => CreateAsync(c, t, userId, layerId, tag, exceptions, token), token);

    public Task<ColorWriteResult> UpdateAsync(int userId, int layerId, int tagId, ColorBulkTagValues tag, CancellationToken token = default) =>
        WriteAsync((c, t) => UpdateAsync(c, t, userId, layerId, tagId, tag, token), token);

    public Task<ColorWriteResult> DeleteAsync(int userId, int layerId, int tagId, CancellationToken token = default) =>
        WriteAsync((c, t) => DeleteAsync(c, t, userId, layerId, tagId, token), token);

    public Task<ColorWriteResult> AddExceptionAsync(int userId, int layerId, int tagId, ColorExceptionRow exception, CancellationToken token = default) =>
        WriteAsync((c, t) => AddExceptionAsync(c, t, userId, layerId, tagId, exception, token), token);

    public Task<ColorWriteResult> RemoveExceptionAsync(int userId, int layerId, int tagId, int lxxRefId, int position, int occurrence,
        CancellationToken token = default) =>
        WriteAsync((c, t) => RemoveExceptionAsync(c, t, userId, layerId, tagId, lxxRefId, position, occurrence, token), token);

    public async Task<IReadOnlyList<ColorSourceWordRow>> GetSourceWordsByIdAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds,
        CancellationToken token = default) =>
        await QueryAsync<ColorSourceWordRow>(hebrew ? ColorRuleSql.HebrewById : ColorRuleSql.GreekById, new { Ids = stepWordIds.ToArray() }, token);

    public async Task<IReadOnlyList<ColorSourceWordRow>> GetSourceWordsOfVersesAsync(bool hebrew, IReadOnlyCollection<int> lxxRefIds,
        CancellationToken token = default) =>
        await QueryAsync<ColorSourceWordRow>(hebrew ? ColorRuleSql.HebrewByVerse : ColorRuleSql.GreekByVerse, new { Ids = lxxRefIds.ToArray() }, token);

    public async Task<IReadOnlyList<ColorSourceWordRow>> FindSourceWordsAsync(bool hebrew, ColorSourceFilter filter, CancellationToken token = default) =>
        await QueryAsync<ColorSourceWordRow>(hebrew ? ColorRuleSql.HebrewCandidates : ColorRuleSql.GreekCandidates,
            new { filter.StrongsPattern, filter.GrammarPattern }, token);

    public async Task<IReadOnlyList<ColorGermanLinkRow>> GetGermanLinksAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds,
        CancellationToken token = default) =>
        stepWordIds.Count == 0
            ? []
            : await QueryAsync<ColorGermanLinkRow>(hebrew ? ColorRuleSql.HebrewLinks : ColorRuleSql.GreekLinks, new { Ids = stepWordIds.ToArray() }, token);

    public async Task<IReadOnlyList<ColorGermanTextRow>> GetGermanWordsAsync(IReadOnlyCollection<int> hebRefIds, CancellationToken token = default) =>
        await QueryAsync<ColorGermanTextRow>(ColorRuleSql.GermanWords, new { Ids = hebRefIds.ToArray() }, token);

    public async Task<IReadOnlyList<ColorGermanTextRow>> GetMorphologyAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default) =>
        await QueryAsync<ColorGermanTextRow>(ColorRuleSql.Morphology, new { From = fromHebRefId, To = toHebRefId }, token);

    public async Task<IReadOnlyDictionary<int, List<string>>> GetGroupKeysAsync(IReadOnlyCollection<int> groupIds, CancellationToken token = default)
    {
        const string sql = """
                           SELECT g."Id" AS "GroupId"
                                , k."StrongsKey"
                           FROM "unshackled-word"."ColorWordGroups" g
                               LEFT JOIN "unshackled-word"."ColorWordGroupKeys" k ON k."GroupId" = g."Id"
                           WHERE 1=1
                               AND g."Id" = ANY(@GroupIds)
                           """;

        if (groupIds.Count == 0)
        {
            return new Dictionary<int, List<string>>();
        }

        var rows = await QueryAsync<(int GroupId, string? StrongsKey)>(sql, new { GroupIds = groupIds.ToArray() }, token);

        return rows.GroupBy(r => r.GroupId).ToDictionary(g => g.Key, g => g.Select(r => r.StrongsKey).OfType<string>().ToList());
    }

    public static async Task<IReadOnlyList<ColorBulkTagRecord>> ListAsync(IDbConnection c, IDbTransaction? t, int layerId, CancellationToken token)
    {
        const string sql = """
                           SELECT b."Id"
                                , b."StyleId"
                                , b."SortOrder"
                                , b."WordClasses"
                           FROM "unshackled-word"."ColorBulkTags" b
                           WHERE 1=1
                               AND b."LayerId" = @LayerId
                           ORDER BY b."SortOrder", b."Id";

                           SELECT k."BulkTagId"
                                , k."StrongsKey"
                                , k."Excluded"
                           FROM "unshackled-word"."ColorBulkTagKeys" k
                               JOIN "unshackled-word"."ColorBulkTags" b ON b."Id" = k."BulkTagId"
                           WHERE 1=1
                               AND b."LayerId" = @LayerId
                           ORDER BY k."StrongsKey";

                           SELECT e."BulkTagId"
                                , e."LxxRefId"
                                , e."Position"
                                , e."Occurrence"
                                , e."WordHash"
                           FROM "unshackled-word"."ColorBulkTagExceptions" e
                               JOIN "unshackled-word"."ColorBulkTags" b ON b."Id" = e."BulkTagId"
                           WHERE 1=1
                               AND b."LayerId" = @LayerId;

                           SELECT g."BulkTagId"
                                , g."GroupId"
                                , k."StrongsKey"
                           FROM "unshackled-word"."ColorBulkTagGroups" g
                               JOIN "unshackled-word"."ColorBulkTags" b ON b."Id" = g."BulkTagId"
                               LEFT JOIN "unshackled-word"."ColorWordGroupKeys" k ON k."GroupId" = g."GroupId"
                           WHERE 1=1
                               AND b."LayerId" = @LayerId
                           ORDER BY g."GroupId", k."StrongsKey"
                           """;

        await using var results = await c.QueryMultipleAsync(new CommandDefinition(sql, new { LayerId = layerId }, t, cancellationToken: token));
        var tags = (await results.ReadAsync<ColorBulkTagRecord>()).AsList();
        var keys = (await results.ReadAsync<(int BulkTagId, string StrongsKey, bool Excluded)>()).ToLookup(k => k.BulkTagId);
        var exceptions = (await results.ReadAsync<ColorExceptionRow>()).ToLookup(e => e.BulkTagId);
        var groups = (await results.ReadAsync<(int BulkTagId, int GroupId, string? StrongsKey)>()).ToLookup(g => g.BulkTagId);
        foreach (var tag in tags)
        {
            tag.Keys = keys[tag.Id].Where(k => !k.Excluded).Select(k => k.StrongsKey).ToList();
            tag.ExcludedKeys = keys[tag.Id].Where(k => k.Excluded).Select(k => k.StrongsKey).ToList();
            tag.Exceptions = exceptions[tag.Id].ToList();
            tag.GroupIds = groups[tag.Id].Select(g => g.GroupId).Distinct().ToList();
            tag.GroupKeys = groups[tag.Id].Select(g => g.StrongsKey).OfType<string>().Distinct().ToList();
        }

        return tags;
    }

    public static async Task<ColorWriteResult> CreateAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, ColorBulkTagValues tag,
        IReadOnlyList<ColorExceptionRow> exceptions, CancellationToken token)
    {
        const string count = """
                             SELECT count(*)::int4
                             FROM "unshackled-word"."ColorBulkTags" b
                             WHERE 1=1
                                 AND b."LayerId" = @LayerId
                             """;
        const string insert = """
                              INSERT INTO "unshackled-word"."ColorBulkTags" ("LayerId", "StyleId", "WordClasses", "SortOrder")
                              SELECT @LayerId
                                   , @StyleId
                                   , @WordClasses::varchar(10)[]
                                   , COALESCE(@SortOrder::int4, LEAST(COALESCE(max(b."SortOrder") + 1, 0), 32767))
                              FROM "unshackled-word"."ColorBulkTags" b
                              WHERE 1=1
                                  AND b."LayerId" = @LayerId
                              RETURNING "Id"
                              """;

        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (!await StyleInLayerAsync(c, t, layerId, tag.StyleId, token))
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        if (await c.ExecuteScalarAsync<int>(new CommandDefinition(count, new { LayerId = layerId }, t, cancellationToken: token))
            >= ColorLayerLimits.BulkTagsPerLayer)
        {
            return new ColorWriteResult(ColorWriteStatus.LimitReached);
        }

        var tagId = await c.QuerySingleAsync<int>(new CommandDefinition(insert,
            new { LayerId = layerId, tag.StyleId, WordClasses = tag.WordClasses.ToArray(), tag.SortOrder }, t, cancellationToken: token));
        await InsertKeysAsync(c, t, tagId, tag, token);
        await InsertGroupsAsync(c, t, tagId, tag.GroupIds, token);
        await InsertExceptionsAsync(c, t, tagId, exceptions, token);
        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(tagId);
    }

    public static async Task<ColorWriteResult> UpdateAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int tagId, ColorBulkTagValues tag,
        CancellationToken token)
    {
        const string update = """
                              UPDATE "unshackled-word"."ColorBulkTags" b
                              SET "StyleId" = @StyleId
                                , "WordClasses" = @WordClasses::varchar(10)[]
                                , "SortOrder" = COALESCE(@SortOrder::int4, b."SortOrder")
                              WHERE 1=1
                                  AND b."Id" = @TagId
                                  AND b."LayerId" = @LayerId
                              """;
        const string clear = """
                             DELETE FROM "unshackled-word"."ColorBulkTagKeys" k
                             WHERE 1=1
                                 AND k."BulkTagId" = @TagId;

                             DELETE FROM "unshackled-word"."ColorBulkTagGroups" g
                             WHERE 1=1
                                 AND g."BulkTagId" = @TagId
                             """;

        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (!await StyleInLayerAsync(c, t, layerId, tag.StyleId, token)
            || await c.ExecuteAsync(new CommandDefinition(update,
                new { LayerId = layerId, TagId = tagId, tag.StyleId, WordClasses = tag.WordClasses.ToArray(), tag.SortOrder }, t,
                cancellationToken: token)) == 0)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        await c.ExecuteAsync(new CommandDefinition(clear, new { TagId = tagId }, t, cancellationToken: token));
        await InsertKeysAsync(c, t, tagId, tag, token);
        await InsertGroupsAsync(c, t, tagId, tag.GroupIds, token);
        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(tagId);
    }

    public static async Task<ColorWriteResult> DeleteAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int tagId, CancellationToken token)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."ColorBulkTags" b
                           WHERE 1=1
                               AND b."Id" = @TagId
                               AND b."LayerId" = @LayerId
                           """;

        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (await c.ExecuteAsync(new CommandDefinition(sql, new { LayerId = layerId, TagId = tagId }, t, cancellationToken: token)) == 0)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(tagId);
    }

    public static async Task<ColorWriteResult> AddExceptionAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int tagId,
        ColorExceptionRow exception, CancellationToken token)
    {
        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (!await TagInLayerAsync(c, t, layerId, tagId, token))
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        await InsertExceptionsAsync(c, t, tagId, [exception], token);
        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(tagId);
    }

    public static async Task<ColorWriteResult> RemoveExceptionAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int tagId, int lxxRefId,
        int position, int occurrence, CancellationToken token)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."ColorBulkTagExceptions" e
                           WHERE 1=1
                               AND e."BulkTagId" = @TagId
                               AND e."LxxRefId" = @LxxRefId
                               AND e."Position" = @Position
                               AND e."Occurrence" = @Occurrence
                           """;

        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (!await TagInLayerAsync(c, t, layerId, tagId, token))
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        await c.ExecuteAsync(new CommandDefinition(sql, new { TagId = tagId, LxxRefId = lxxRefId, Position = position, Occurrence = occurrence }, t,
            cancellationToken: token));
        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(tagId);
    }

    private static Task InsertGroupsAsync(IDbConnection c, IDbTransaction t, int tagId, IReadOnlyList<int> groupIds, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."ColorBulkTagGroups" ("BulkTagId", "GroupId")
                           SELECT @TagId
                                , g
                           FROM unnest(@GroupIds) AS g
                           """;

        return c.ExecuteAsync(new CommandDefinition(sql, new { TagId = tagId, GroupIds = groupIds.ToArray() }, t, cancellationToken: token));
    }

    private static Task InsertKeysAsync(IDbConnection c, IDbTransaction t, int tagId, ColorBulkTagValues tag, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."ColorBulkTagKeys" ("BulkTagId", "StrongsKey", "Excluded")
                           VALUES (@TagId, @Key, @Excluded)
                           """;

        // an excluded key wins over the same key as a target
        var rows = tag.ExcludedKeys.Select(k => new { TagId = tagId, Key = k, Excluded = true })
            .Concat(tag.Keys.Except(tag.ExcludedKeys).Select(k => new { TagId = tagId, Key = k, Excluded = false }));

        return c.ExecuteAsync(new CommandDefinition(sql, rows, t, cancellationToken: token));
    }

    private static Task InsertExceptionsAsync(IDbConnection c, IDbTransaction t, int tagId, IReadOnlyList<ColorExceptionRow> exceptions,
        CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."ColorBulkTagExceptions" ("BulkTagId", "LxxRefId", "Position", "Occurrence", "WordHash")
                           VALUES (@TagId, @LxxRefId, @Position, @Occurrence, @WordHash)
                           ON CONFLICT ("BulkTagId", "LxxRefId", "Position", "Occurrence") DO UPDATE
                           SET "WordHash" = EXCLUDED."WordHash"
                           """;

        return c.ExecuteAsync(new CommandDefinition(sql,
            exceptions.Select(e => new { TagId = tagId, e.LxxRefId, e.Position, e.Occurrence, e.WordHash }), t, cancellationToken: token));
    }

    private static Task<bool> StyleInLayerAsync(IDbConnection c, IDbTransaction t, int layerId, int styleId, CancellationToken token)
    {
        const string sql = """
                           SELECT EXISTS (SELECT 1
                                          FROM "unshackled-word"."ColorStyles" s
                                          WHERE 1=1
                                              AND s."Id" = @StyleId
                                              AND s."LayerId" = @LayerId)
                           """;

        return c.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new { LayerId = layerId, StyleId = styleId }, t, cancellationToken: token));
    }

    private static Task<bool> TagInLayerAsync(IDbConnection c, IDbTransaction t, int layerId, int tagId, CancellationToken token)
    {
        const string sql = """
                           SELECT EXISTS (SELECT 1
                                          FROM "unshackled-word"."ColorBulkTags" b
                                          WHERE 1=1
                                              AND b."Id" = @TagId
                                              AND b."LayerId" = @LayerId)
                           """;

        return c.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new { LayerId = layerId, TagId = tagId }, t, cancellationToken: token));
    }

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object parameters, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return (await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: token))).AsList();
    }

    private async Task<ColorWriteResult> WriteAsync(Func<IDbConnection, IDbTransaction, Task<ColorWriteResult>> write, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var result = await write(connection, transaction);
        if (result.Status == ColorWriteStatus.Ok)
        {
            transaction.Commit();
        }

        return result;
    }
}
