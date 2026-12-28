using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.ColorLayers;

namespace UnshackledWord.Infrastructure.ColorLayers;

/// <summary>See <see cref="IColorSpanRepository"/>. The static methods run in the caller's transaction.</summary>
public sealed class ColorSpanRepository : IColorSpanRepository
{
    private readonly IDbConnectionFactory _factory;

    public ColorSpanRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<ColorSpanRecord>> ListAsync(int layerId, int bibleBookId, int chapter, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, layerId, bibleBookId, chapter, token);
    }

    public async Task<IReadOnlyList<ColorSpanRecord>> ListLayerAsync(int layerId, CancellationToken token = default)
    {
        const string sql = """
                           SELECT s."Id"
                                , s."StyleId"
                                , s."BibleBookId"
                                , s."Chapter"
                           FROM "unshackled-word"."ColorSpans" s
                           WHERE 1=1
                               AND s."LayerId" = @LayerId
                           ORDER BY s."Id";

                           SELECT w."SpanId"
                                , w."LxxRefId"
                                , w."Position"
                                , w."Occurrence"
                                , w."WordHash"
                           FROM "unshackled-word"."ColorSpanWords" w
                               JOIN "unshackled-word"."ColorSpans" s ON s."Id" = w."SpanId"
                           WHERE 1=1
                               AND s."LayerId" = @LayerId;

                           SELECT g."SpanId"
                                , g."HebRefId"
                                , g."PositionInVerse"
                                , g."Added"
                                , g."WordHash"
                           FROM "unshackled-word"."ColorSpanGerman" g
                               JOIN "unshackled-word"."ColorSpans" s ON s."Id" = g."SpanId"
                           WHERE 1=1
                               AND s."LayerId" = @LayerId
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(sql, new { LayerId = layerId }, cancellationToken: token));
        var spans = (await results.ReadAsync<ColorSpanRecord>()).AsList();
        var words = (await results.ReadAsync<ColorSpanWordRow>()).ToLookup(w => w.SpanId);
        var german = (await results.ReadAsync<ColorSpanGermanRow>()).ToLookup(g => g.SpanId);
        foreach (var span in spans)
        {
            span.Words = words[span.Id].ToList();
            span.German = german[span.Id].ToList();
        }

        return spans;
    }

    public async Task<ColorSpanRecord?> FindAsync(int layerId, int spanId, CancellationToken token = default)
    {
        const string sql = """
                           SELECT s."Id"
                                , s."StyleId"
                                , s."BibleBookId"
                                , s."Chapter"
                           FROM "unshackled-word"."ColorSpans" s
                           WHERE 1=1
                               AND s."Id" = @SpanId
                               AND s."LayerId" = @LayerId
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await connection.QuerySingleOrDefaultAsync<ColorSpanRecord>(new CommandDefinition(sql, new { LayerId = layerId, SpanId = spanId },
            cancellationToken: token));
    }

    public Task<ColorWriteResult> CreateAsync(int userId, int layerId, ColorSpanValues span, CancellationToken token = default) =>
        WriteAsync((c, t) => CreateAsync(c, t, userId, layerId, span, token), token);

    public Task<ColorWriteResult> UpdateAsync(int userId, int layerId, int spanId, int styleId, ColorSpanValues? content,
        CancellationToken token = default) =>
        WriteAsync((c, t) => UpdateAsync(c, t, userId, layerId, spanId, styleId, content, token), token);

    public Task<ColorWriteResult> DeleteAsync(int userId, int layerId, int spanId, CancellationToken token = default) =>
        WriteAsync((c, t) => DeleteAsync(c, t, userId, layerId, spanId, token), token);

    public static async Task<IReadOnlyList<ColorSpanRecord>> ListAsync(IDbConnection c, IDbTransaction? t, int layerId, int bibleBookId, int chapter,
        CancellationToken token)
    {
        const string sql = """
                           SELECT s."Id"
                                , s."StyleId"
                                , s."BibleBookId"
                                , s."Chapter"
                           FROM "unshackled-word"."ColorSpans" s
                           WHERE 1=1
                               AND s."LayerId" = @LayerId
                               AND s."BibleBookId" = @BibleBookId
                               AND s."Chapter" = @Chapter
                           ORDER BY s."Id";

                           SELECT w."SpanId"
                                , w."LxxRefId"
                                , w."Position"
                                , w."Occurrence"
                                , w."WordHash"
                           FROM "unshackled-word"."ColorSpanWords" w
                               JOIN "unshackled-word"."ColorSpans" s ON s."Id" = w."SpanId"
                           WHERE 1=1
                               AND s."LayerId" = @LayerId
                               AND s."BibleBookId" = @BibleBookId
                               AND s."Chapter" = @Chapter;

                           SELECT g."SpanId"
                                , g."HebRefId"
                                , g."PositionInVerse"
                                , g."Added"
                                , g."WordHash"
                           FROM "unshackled-word"."ColorSpanGerman" g
                               JOIN "unshackled-word"."ColorSpans" s ON s."Id" = g."SpanId"
                           WHERE 1=1
                               AND s."LayerId" = @LayerId
                               AND s."BibleBookId" = @BibleBookId
                               AND s."Chapter" = @Chapter
                           """;

        await using var results = await c.QueryMultipleAsync(new CommandDefinition(sql,
            new { LayerId = layerId, BibleBookId = bibleBookId, Chapter = chapter }, t, cancellationToken: token));
        var spans = (await results.ReadAsync<ColorSpanRecord>()).AsList();
        var words = (await results.ReadAsync<ColorSpanWordRow>()).ToLookup(w => w.SpanId);
        var german = (await results.ReadAsync<ColorSpanGermanRow>()).ToLookup(g => g.SpanId);
        foreach (var span in spans)
        {
            span.Words = words[span.Id].ToList();
            span.German = german[span.Id].ToList();
        }

        return spans;
    }

    public static async Task<ColorWriteResult> CreateAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, ColorSpanValues span,
        CancellationToken token)
    {
        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        if (!await StyleInLayerAsync(c, t, layerId, span.StyleId, token))
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        const string count = """
                             SELECT count(*)::int4
                             FROM "unshackled-word"."ColorSpans" s
                             WHERE 1=1
                                 AND s."LayerId" = @LayerId
                             """;
        if (await c.ExecuteScalarAsync<int>(new CommandDefinition(count, new { LayerId = layerId }, t, cancellationToken: token))
            >= ColorLayerLimits.SpansPerLayer)
        {
            return new ColorWriteResult(ColorWriteStatus.LimitReached);
        }

        const string insert = """
                              INSERT INTO "unshackled-word"."ColorSpans" ("LayerId", "StyleId", "BibleBookId", "Chapter")
                              VALUES (@LayerId, @StyleId, @BibleBookId, @Chapter)
                              RETURNING "Id"
                              """;
        var spanId = await c.ExecuteScalarAsync<int>(new CommandDefinition(insert,
            new { LayerId = layerId, span.StyleId, span.BibleBookId, span.Chapter }, t, cancellationToken: token));
        await InsertContentAsync(c, t, spanId, span, token);
        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(spanId);
    }

    public static async Task<ColorWriteResult> UpdateAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int spanId, int styleId,
        ColorSpanValues? content, CancellationToken token)
    {
        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        const string update = """
                              UPDATE "unshackled-word"."ColorSpans" s
                              SET "StyleId" = @StyleId
                              WHERE 1=1
                                  AND s."Id" = @SpanId
                                  AND s."LayerId" = @LayerId
                              """;
        if (!await StyleInLayerAsync(c, t, layerId, styleId, token)
            || await c.ExecuteAsync(new CommandDefinition(update, new { LayerId = layerId, SpanId = spanId, StyleId = styleId }, t,
                cancellationToken: token)) == 0)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        if (content is not null)
        {
            const string clear = """
                                 DELETE FROM "unshackled-word"."ColorSpanWords" w
                                 WHERE 1=1
                                     AND w."SpanId" = @SpanId;

                                 DELETE FROM "unshackled-word"."ColorSpanGerman" g
                                 WHERE 1=1
                                     AND g."SpanId" = @SpanId
                                 """;
            await c.ExecuteAsync(new CommandDefinition(clear, new { SpanId = spanId }, t, cancellationToken: token));
            await InsertContentAsync(c, t, spanId, content, token);
        }

        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(spanId);
    }

    public static async Task<ColorWriteResult> DeleteAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, int spanId,
        CancellationToken token)
    {
        if (await ColorLayerRepository.LockForWriteAsync(c, t, userId, layerId, token) is { } refused)
        {
            return refused;
        }

        const string sql = """
                           DELETE FROM "unshackled-word"."ColorSpans" s
                           WHERE 1=1
                               AND s."Id" = @SpanId
                               AND s."LayerId" = @LayerId
                           """;
        if (await c.ExecuteAsync(new CommandDefinition(sql, new { LayerId = layerId, SpanId = spanId }, t, cancellationToken: token)) == 0)
        {
            return new ColorWriteResult(ColorWriteStatus.NotFound);
        }

        await ColorLayerRepository.TouchLayerAsync(c, t, layerId, token);

        return ColorWriteResult.Ok(spanId);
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

    private static async Task InsertContentAsync(IDbConnection c, IDbTransaction t, int spanId, ColorSpanValues span, CancellationToken token)
    {
        const string words = """
                             INSERT INTO "unshackled-word"."ColorSpanWords" ("SpanId", "LxxRefId", "Position", "Occurrence", "WordHash")
                             VALUES (@SpanId, @LxxRefId, @Position, @Occurrence, @WordHash)
                             """;
        const string german = """
                              INSERT INTO "unshackled-word"."ColorSpanGerman" ("SpanId", "HebRefId", "PositionInVerse", "Added", "WordHash")
                              VALUES (@SpanId, @HebRefId, @PositionInVerse, @Added, @WordHash)
                              """;

        await c.ExecuteAsync(new CommandDefinition(words,
            span.Words.Select(w => new { SpanId = spanId, w.LxxRefId, w.Position, w.Occurrence, w.WordHash }), t, cancellationToken: token));
        await c.ExecuteAsync(new CommandDefinition(german,
            span.German.Select(g => new { SpanId = spanId, g.HebRefId, g.PositionInVerse, g.Added, g.WordHash }), t, cancellationToken: token));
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
