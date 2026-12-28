using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.ColorLayers;

/// <summary>
/// Dapper access to <c>ColorLayers</c> and <c>ColorStyles</c> (roadmap 0044.3). The instance methods open a connection and commit; the static ones run on a given
/// connection and transaction so the database tests can roll back.
/// </summary>
public sealed class ColorLayerRepository : IColorLayerRepository
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IDbConnectionFactory _factory;
    private readonly IAdminLogRepository _adminLog;

    public ColorLayerRepository(IDbConnectionFactory factory, IAdminLogRepository adminLog)
    {
        _factory = factory;
        _adminLog = adminLog;
    }

    public async Task<IReadOnlyList<ColorLayerRecord>> ListAsync(ColorLayerViewer viewer, int? layerId = null, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, viewer, layerId, token);
    }

    public async Task<IReadOnlyList<ColorStyleRecord>> ListStylesAsync(IReadOnlyCollection<int> layerIds, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListStylesAsync(connection, null, layerIds, token);
    }

    public Task<ColorWriteResult> CreateLayerAsync(int userId, string name, string? description, CancellationToken token = default) =>
        WriteAsync((c, t) => CreateLayerAsync(c, t, userId, name, description, token), token);

    public Task<ColorWriteResult> UpdateLayerAsync(int userId, int layerId, string name, string? description, CancellationToken token = default) =>
        WriteAsync((c, t) => UpdateLayerAsync(c, t, userId, layerId, name, description, token), token);

    public Task<ColorWriteResult> DeleteLayerAsync(int userId, int layerId, CancellationToken token = default) =>
        WriteAsync((c, t) => DeleteLayerAsync(c, t, userId, layerId, token), token);

    public Task<ColorWriteResult> SetInSeedAsync(int layerId, bool inSeed, CancellationToken token = default) =>
        WriteAsync((c, t) => SetInSeedAsync(c, t, layerId, inSeed, token), token);

    public Task<ColorWriteResult> SetHiddenAsync(int maintainerId, int layerId, bool hidden, string? reason, CancellationToken token = default) =>
        WriteAsync((c, t) => SetHiddenAsync(c, t, _adminLog, maintainerId, layerId, hidden, reason, token), token);

    public Task<ColorWriteResult> CreateStyleAsync(int userId, int layerId, ColorStyleValues style, CancellationToken token = default) =>
        WriteAsync((c, t) => CreateStyleAsync(c, t, userId, layerId, style, token), token);

    public Task<ColorWriteResult> UpdateStyleAsync(int userId, int layerId, int styleId, ColorStyleValues style, CancellationToken token = default) =>
        WriteAsync((c, t) => UpdateStyleAsync(c, t, userId, layerId, styleId, style, token), token);

    public Task<ColorWriteResult> DeleteStyleAsync(int userId, int layerId, int styleId, int? moveTo, bool withTags, CancellationToken token = default) =>
        WriteAsync((c, t) => DeleteStyleAsync(c, t, userId, layerId, styleId, moveTo, withTags, token), token);

    public static async Task<IReadOnlyList<ColorLayerRecord>> ListAsync(IDbConnection c, IDbTransaction? t, ColorLayerViewer viewer, int? layerId = null,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT l."Id"
                                , l."Name"
                                , l."Description"
                                , l."CreatorUserId"
                                , u."DisplayName" AS "CreatorName"
                                , l."InSeed"
                                , l."HiddenAt"
                                , l."HiddenReason"
                                , l."UpdatedAt"
                                , (SELECT count(*)::int4 FROM "unshackled-word"."ColorSpans" s WHERE s."LayerId" = l."Id") AS "SpanCount"
                                , (SELECT count(*)::int4 FROM "unshackled-word"."ColorBulkTags" b WHERE b."LayerId" = l."Id") AS "BulkTagCount"
                           FROM "unshackled-word"."ColorLayers" l
                               LEFT JOIN "unshackled-word"."Users" u ON u."Id" = l."CreatorUserId"
                           WHERE 1=1
                               AND (@LayerId::int4 IS NULL OR l."Id" = @LayerId)
                               AND (l."HiddenAt" IS NULL OR @IsMaintainer OR l."CreatorUserId" = @UserId::int4)
                           ORDER BY lower(l."Name"), l."Id"
                           """;

        return (await c.QueryAsync<ColorLayerRecord>(new CommandDefinition(sql, new { LayerId = layerId, viewer.IsMaintainer, viewer.UserId }, t,
            cancellationToken: token))).AsList();
    }

    public static async Task<IReadOnlyList<ColorStyleRecord>> ListStylesAsync(IDbConnection c, IDbTransaction? t, IReadOnlyCollection<int> layerIds,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT st."Id"
                                , st."LayerId"
                                , st."Name"
                                , st."SortOrder"
                                , st."Background"
                                , st."Brackets"
                                , st."Quotes"
                                , st."QuotesDouble"
                                , st."Underline"
                                , st."DottedUnderline"
                                , st."Box"
                                , st."Circle"
                                , st."MarginLine"
                                , st."Bold"
                                , st."Italic"
                                , (SELECT count(*)::int4 FROM "unshackled-word"."ColorSpans" s WHERE s."StyleId" = st."Id") AS "SpanCount"
                                , (SELECT count(*)::int4 FROM "unshackled-word"."ColorBulkTags" b WHERE b."StyleId" = st."Id") AS "BulkTagCount"
                           FROM "unshackled-word"."ColorStyles" st
                           WHERE 1=1
                               AND st."LayerId" = ANY(@LayerIds)
                           ORDER BY st."LayerId", st."SortOrder", st."Id"
                           """;

        return (await c.QueryAsync<ColorStyleRecord>(new CommandDefinition(sql, new { LayerIds = layerIds.ToArray() }, t, cancellationToken: token))).AsList();
    }

    public static async Task<ColorWriteResult> CreateLayerAsync(IDbConnection c, IDbTransaction t, int userId, string name, string? description,
        CancellationToken token = default)
    {
        // The user row is locked so that two requests at once cannot both take the last free place.
        const string lockUser = """
                                SELECT u."Id"
                                FROM "unshackled-word"."Users" u
                                WHERE 1=1
                                    AND u."Id" = @UserId
                                FOR NO KEY UPDATE
                                """;
        const string count = """
                             SELECT count(*)::int4
                             FROM "unshackled-word"."ColorLayers" l
                             WHERE 1=1
                                 AND l."CreatorUserId" = @UserId
                             """;
        const string insert = """
                              INSERT INTO "unshackled-word"."ColorLayers" ("SeedKey", "Name", "Description", "CreatorUserId", "Cc0ConfirmedAt")
                              VALUES (gen_random_uuid(), @Name, @Description, @UserId, now())
                              RETURNING "Id"
                              """;

        await c.ExecuteAsync(new CommandDefinition(lockUser, new { UserId = userId }, t, cancellationToken: token));
        if (await c.ExecuteScalarAsync<int>(new CommandDefinition(count, new { UserId = userId }, t, cancellationToken: token)) >= ColorLayerLimits.LayersPerUser)
        {
            return new ColorWriteResult(ColorWriteStatus.LimitReached);
        }

        return ColorWriteResult.Ok(await c.QuerySingleAsync<int>(new CommandDefinition(insert, new { Name = name, Description = description, UserId = userId }, t,
            cancellationToken: token)));
    }

    public static async Task<ColorWriteResult> UpdateLayerAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, string name, string? description,
        CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."ColorLayers" l
                           SET "Name" = @Name
                             , "Description" = @Description
                             , "UpdatedAt" = clock_timestamp()
                           WHERE 1=1
                               AND l."Id" = @LayerId
                           """;

        if (await LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        await c.ExecuteAsync(new CommandDefinition(sql, new { LayerId = layerId, Name = name, Description = description }, t, cancellationToken: token));

        return ColorWriteResult.Ok(layerId);
    }

    public static async Task<ColorWriteResult> DeleteLayerAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, CancellationToken token = default)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."ColorLayers" l
                           WHERE 1=1
                               AND l."Id" = @LayerId
                           """;

        if (await LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        await c.ExecuteAsync(new CommandDefinition(sql, new { LayerId = layerId }, t, cancellationToken: token));

        return ColorWriteResult.Ok(layerId);
    }

    public static async Task<ColorWriteResult> SetInSeedAsync(IDbConnection c, IDbTransaction t, int layerId, bool inSeed, CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."ColorLayers" l
                           SET "InSeed" = @InSeed
                           WHERE 1=1
                               AND l."Id" = @LayerId
                           """;

        return await c.ExecuteAsync(new CommandDefinition(sql, new { LayerId = layerId, InSeed = inSeed }, t, cancellationToken: token)) == 0
            ? new ColorWriteResult(ColorWriteStatus.NotFound)
            : ColorWriteResult.Ok(layerId);
    }

    public static async Task<ColorWriteResult> SetHiddenAsync(IDbConnection c, IDbTransaction t, IAdminLogRepository adminLog, int maintainerId, int layerId,
        bool hidden, string? reason, CancellationToken token = default)
    {
        const string lockLayer = """
                                 SELECT l."Id"
                                      , l."Name"
                                      , l."CreatorUserId"
                                      , l."HiddenAt"
                                      , l."HiddenReason"
                                 FROM "unshackled-word"."ColorLayers" l
                                 WHERE 1=1
                                     AND l."Id" = @LayerId
                                 FOR UPDATE
                                 """;
        const string update = """
                              UPDATE "unshackled-word"."ColorLayers" l
                              SET "HiddenAt" = CASE WHEN @Hidden THEN COALESCE(l."HiddenAt", now()) END
                                , "HiddenReason" = CASE WHEN @Hidden THEN @Reason END
                              WHERE 1=1
                                  AND l."Id" = @LayerId
                              """;

        var layer = await c.QuerySingleOrDefaultAsync<ColorLayerRecord>(new CommandDefinition(lockLayer, new { LayerId = layerId }, t, cancellationToken: token));
        if (layer is null)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        if (layer.HiddenAt is not null == hidden && (!hidden || layer.HiddenReason == reason))
        {
            return ColorWriteResult.Ok(layerId);
        }

        await c.ExecuteAsync(new CommandDefinition(update, new { LayerId = layerId, Hidden = hidden, Reason = reason }, t, cancellationToken: token));
        var details = JsonSerializer.Serialize(new { colorLayerId = layerId, name = layer.Name, reason }, Json);
        await adminLog.AppendAsync(new AdminLogEntry(maintainerId, hidden ? AdminLogActions.ColorLayerHidden : AdminLogActions.ColorLayerUnhidden,
            layer.CreatorUserId, DetailsJson: details), t, token);

        return ColorWriteResult.Ok(layerId);
    }

    public static async Task<ColorWriteResult> CreateStyleAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, ColorStyleValues style,
        CancellationToken token = default)
    {
        const string count = """
                             SELECT count(*)::int4
                             FROM "unshackled-word"."ColorStyles" st
                             WHERE 1=1
                                 AND st."LayerId" = @LayerId
                             """;
        const string insert = """
                              INSERT INTO "unshackled-word"."ColorStyles" ("LayerId", "Name", "SortOrder", "Background", "Brackets", "Quotes", "QuotesDouble", "Underline",
                                                                           "DottedUnderline", "Box", "Circle", "MarginLine", "Bold", "Italic")
                              SELECT @LayerId
                                   , @Name
                                   , COALESCE(@SortOrder::int4, LEAST(COALESCE(max(st."SortOrder") + 1, 0), 32767))
                                   , @Background
                                   , @Brackets
                                   , @Quotes
                                   , @QuotesDouble
                                   , @Underline
                                   , @DottedUnderline
                                   , @Box
                                   , @Circle
                                   , @MarginLine
                                   , @Bold
                                   , @Italic
                              FROM "unshackled-word"."ColorStyles" st
                              WHERE 1=1
                                  AND st."LayerId" = @LayerId
                              RETURNING "Id"
                              """;

        if (await LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (await c.ExecuteScalarAsync<int>(new CommandDefinition(count, new { LayerId = layerId }, t, cancellationToken: token)) >= ColorLayerLimits.StylesPerLayer)
        {
            return new ColorWriteResult(ColorWriteStatus.LimitReached);
        }

        var styleId = await c.QuerySingleAsync<int>(new CommandDefinition(insert, StyleParameters(layerId, 0, style), t, cancellationToken: token));
        await TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(styleId);
    }

    public static async Task<ColorWriteResult> UpdateStyleAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int styleId, ColorStyleValues style,
        CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."ColorStyles" st
                           SET "Name" = @Name
                             , "SortOrder" = COALESCE(@SortOrder::int4, st."SortOrder")
                             , "Background" = @Background
                             , "Brackets" = @Brackets
                             , "Quotes" = @Quotes
                             , "QuotesDouble" = @QuotesDouble
                             , "Underline" = @Underline
                             , "DottedUnderline" = @DottedUnderline
                             , "Box" = @Box
                             , "Circle" = @Circle
                             , "MarginLine" = @MarginLine
                             , "Bold" = @Bold
                             , "Italic" = @Italic
                           WHERE 1=1
                               AND st."Id" = @StyleId
                               AND st."LayerId" = @LayerId
                           """;

        if (await LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (await c.ExecuteAsync(new CommandDefinition(sql, StyleParameters(layerId, styleId, style), t, cancellationToken: token)) == 0)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        await TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(styleId);
    }

    public static async Task<ColorWriteResult> DeleteStyleAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int styleId, int? moveTo, bool withTags,
        CancellationToken token = default)
    {
        const string move = """
                            UPDATE "unshackled-word"."ColorSpans" s
                            SET "StyleId" = @MoveTo
                            WHERE 1=1
                                AND s."StyleId" = @StyleId;

                            UPDATE "unshackled-word"."ColorBulkTags" b
                            SET "StyleId" = @MoveTo
                            WHERE 1=1
                                AND b."StyleId" = @StyleId;
                            """;
        const string deleteTags = """
                                  DELETE FROM "unshackled-word"."ColorSpans" s
                                  WHERE 1=1
                                      AND s."StyleId" = @StyleId;

                                  DELETE FROM "unshackled-word"."ColorBulkTags" b
                                  WHERE 1=1
                                      AND b."StyleId" = @StyleId;
                                  """;
        const string deleteStyle = """
                                   DELETE FROM "unshackled-word"."ColorStyles" st
                                   WHERE 1=1
                                       AND st."Id" = @StyleId
                                   """;

        if (await LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        var styles = await ListStylesAsync(c, t, [layerId], token);
        if (styles.SingleOrDefault(s => s.Id == styleId) is not { } style)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        var usage = new ColorStyleUsage(style.SpanCount, style.BulkTagCount);
        var check = ColorLayerRules.CheckStyleDelete(usage, styleId, moveTo, styles.Any(s => s.Id == moveTo), withTags);
        if (check != ColorWriteStatus.Ok)
        {
            return new ColorWriteResult(check, Usage: usage);
        }

        if (usage.Any)
        {
            await c.ExecuteAsync(new CommandDefinition(moveTo is null ? deleteTags : move, new { StyleId = styleId, MoveTo = moveTo }, t, cancellationToken: token));
        }

        await c.ExecuteAsync(new CommandDefinition(deleteStyle, new { StyleId = styleId }, t, cancellationToken: token));
        await TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(styleId);
    }

    /// <summary>Locks the layer until the end of the transaction. Null = the user may write, otherwise the refusal.</summary>
    internal static async Task<ColorWriteResult?> LockForWriteAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, CancellationToken token)
    {
        const string sql = """
                           SELECT l."Id"
                                , l."CreatorUserId"
                           FROM "unshackled-word"."ColorLayers" l
                           WHERE 1=1
                               AND l."Id" = @LayerId
                           FOR UPDATE
                           """;

        var layer = await c.QuerySingleOrDefaultAsync<ColorLayerRecord>(new CommandDefinition(sql, new { LayerId = layerId }, t, cancellationToken: token));
        if (layer is null)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        return ColorLayerRules.MayWrite(layer.CreatorUserId, userId) ? null : new ColorWriteResult(ColorWriteStatus.Forbidden);
    }

    /// <summary>Every write below the layer sets its <c>UpdatedAt</c>. clock_timestamp(): the time after the lock, not the start of the transaction, so it never goes back.</summary>
    internal static Task TouchLayerAsync(IDbConnection c, IDbTransaction t, int layerId, CancellationToken token)
    {
        const string sql = """
                           UPDATE "unshackled-word"."ColorLayers" l
                           SET "UpdatedAt" = clock_timestamp()
                           WHERE 1=1
                               AND l."Id" = @LayerId
                           """;

        return c.ExecuteAsync(new CommandDefinition(sql, new { LayerId = layerId }, t, cancellationToken: token));
    }

    private static object StyleParameters(int layerId, int styleId, ColorStyleValues style) => new
    {
        LayerId = layerId,
        StyleId = styleId,
        style.Name,
        style.SortOrder,
        style.Background,
        style.Brackets,
        style.Quotes,
        style.QuotesDouble,
        style.Underline,
        style.DottedUnderline,
        style.Box,
        style.Circle,
        style.MarginLine,
        style.Bold,
        style.Italic,
    };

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
