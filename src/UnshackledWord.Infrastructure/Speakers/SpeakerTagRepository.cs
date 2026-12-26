using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;

namespace UnshackledWord.Infrastructure.Speakers;

/// <summary>
/// Dapper access to <c>SpeakerWordTags</c>, <c>SpeakerTagAudit</c> and the writes of <c>Speakers</c> (roadmap 0041.6, migration 0083). The instance
/// methods own the transaction; the static ones run on a given one so the database tests can roll back.
/// </summary>
public sealed class SpeakerTagRepository : ISpeakerTagRepository
{
    /// <summary>First key of the advisory locks: writes of one chapter (second key book * 1000 + chapter); creation of speakers (second key 0).</summary>
    public const int LockClass = 410_006;

    private const string SpeakerCreatedAction = "speaker_created";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IDbConnectionFactory _factory;

    public SpeakerTagRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task ApplyAsync(SpeakerTagWrite write, IReadOnlyCollection<int> stepWordIds,
        Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await ApplyAsync(connection, transaction, write, stepWordIds, plan, token);

        transaction.Commit();
    }

    public async Task<bool> SpeakerExistsAsync(int speakerId, CancellationToken token = default)
    {
        const string sql = """
                           SELECT EXISTS (
                               SELECT 1
                               FROM "unshackled-word"."Speakers" s
                               WHERE 1=1
                                   AND s."Id" = @SpeakerId
                           )
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new { SpeakerId = speakerId }, cancellationToken: token));
    }

    public async Task<IReadOnlyList<SpeakerRow>> SearchAsync(string? query, int limit, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await SearchAsync(connection, null, query, limit, token);
    }

    public async Task<SpeakerRow?> CreateAsync(string nameDe, string nameEn, int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var speaker = await CreateAsync(connection, transaction, nameDe, nameEn, userId, token);

        transaction.Commit();
        return speaker;
    }

    public static async Task ApplyAsync(IDbConnection connection, IDbTransaction transaction, SpeakerTagWrite write, IReadOnlyCollection<int> stepWordIds,
        Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default)
    {
        await LockChapterAsync(connection, transaction, write.BibleBookId, write.Chapter, token);
        var words = await ReadValuesAsync(connection, transaction, write.Hebrew, stepWordIds, token);

        var changes = plan(words);
        if (changes is null || changes.Count == 0)
        {
            return;
        }

        const string upsert = """
                              INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source", "AgentRunId", "UpdatedByUserId")
                              VALUES (@LxxRefId, @Position, @Occurrence, 'confirmed', @SpeakerId, @WordHash, @Source, @AgentRunId, @UserId)
                              ON CONFLICT ("LxxRefId", "Position", "Occurrence", "Status") DO UPDATE
                                  SET "SpeakerId" = EXCLUDED."SpeakerId"
                                    , "WordHash" = EXCLUDED."WordHash"
                                    , "Source" = EXCLUDED."Source"
                                    , "AgentRunId" = EXCLUDED."AgentRunId"
                                    , "UpdatedByUserId" = EXCLUDED."UpdatedByUserId"
                                    , "UpdatedAt" = now()
                              """;

        const string delete = """
                              DELETE FROM "unshackled-word"."SpeakerWordTags"
                              WHERE 1=1
                                  AND "LxxRefId" = @LxxRefId
                                  AND "Position" = @Position
                                  AND "Occurrence" = @Occurrence
                                  AND "Status" = 'confirmed'
                              """;

        var upserts = changes.Where(c => c.After is not null)
            .Select(c => new { c.LxxRefId, c.Position, c.Occurrence, c.After!.SpeakerId, c.After.WordHash, c.After.Source, write.AgentRunId, write.UserId })
            .ToList();
        await connection.ExecuteAsync(new CommandDefinition(upsert, upserts, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(delete,
            changes.Where(c => c.After is null).Select(c => new { c.LxxRefId, c.Position, c.Occurrence }).ToList(), transaction, cancellationToken: token));

        await AuditAsync(connection, transaction, write.Action, write.BibleBookId, write.Chapter,
            AuditJson(changes, c => c.Before), AuditJson(changes, c => c.After), write.UserId, token);
    }

    /// <summary>The lock every write of a chapter takes, until the end of the transaction.</summary>
    public static Task LockChapterAsync(IDbConnection connection, IDbTransaction transaction, int bibleBookId, int chapter, CancellationToken token = default) =>
        LockAsync(connection, transaction, bibleBookId * 1000 + chapter, token);

    /// <summary>The lock every creation of a speaker takes, until the end of the transaction.</summary>
    public static Task LockSpeakersAsync(IDbConnection connection, IDbTransaction transaction, CancellationToken token = default) =>
        LockAsync(connection, transaction, 0, token);

    public static async Task<IReadOnlyList<SpeakerStepValueRow>> ReadValuesAsync(IDbConnection connection, IDbTransaction transaction, bool hebrew,
        IReadOnlyCollection<int> stepWordIds, CancellationToken token = default) =>
        (await connection.QueryAsync<SpeakerStepValueRow>(new CommandDefinition(hebrew ? SpeakerChapterSql.HebrewValues : SpeakerChapterSql.GreekValues,
            new { Ids = stepWordIds.ToArray() }, transaction, cancellationToken: token))).AsList();

    public static async Task<IReadOnlyList<SpeakerRow>> SearchAsync(IDbConnection connection, IDbTransaction? transaction, string? query, int limit,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT s."Id"
                                , s."Key"
                                , s."NameDe"
                                , s."NameEn"
                                , s."ColorRank"
                           FROM "unshackled-word"."Speakers" s
                           WHERE 1=1
                               AND (s."NameDe" ILIKE @Contains OR s."NameEn" ILIKE @Contains OR s."Key" ILIKE @Contains)
                           ORDER BY (s."NameDe" ILIKE @Prefix OR s."NameEn" ILIKE @Prefix) DESC
                                  , COALESCE(s."ColorRank", -1)
                                  , s."NameEn"
                                  , s."Id"
                           LIMIT @Limit
                           """;

        var escaped = (query ?? string.Empty).Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        var rows = await connection.QueryAsync<SpeakerRow>(new CommandDefinition(sql,
            new { Contains = $"%{escaped}%", Prefix = $"{escaped}%", Limit = limit }, transaction, cancellationToken: token));
        return rows.AsList();
    }

    public static async Task<SpeakerRow?> CreateAsync(IDbConnection connection, IDbTransaction transaction, string nameDe, string nameEn, int userId,
        CancellationToken token = default)
    {
        await LockAsync(connection, transaction, 0, token);

        const string checks = """
                              SELECT EXISTS (SELECT 1
                                             FROM "unshackled-word"."Speakers" s
                                             WHERE NOT s."AppCreated") "Imported"
                                   , EXISTS (SELECT 1
                                             FROM "unshackled-word"."Speakers" s
                                             WHERE 1=1
                                                 AND lower(s."NameDe") = lower(@NameDe)
                                                 AND lower(s."NameEn") = lower(@NameEn)) "Duplicate"
                              """;

        var (imported, duplicate) = await connection.QuerySingleAsync<(bool Imported, bool Duplicate)>(
            new CommandDefinition(checks, new { NameDe = nameDe, NameEn = nameEn }, transaction, cancellationToken: token));
        if (!imported)
        {
            throw new SpeakersNotImportedException();
        }

        if (duplicate)
        {
            return null;
        }

        var key = SpeakerKey.From(nameEn, nameDe);
        var taken = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT "Key"
            FROM "unshackled-word"."Speakers"
            WHERE "Key" LIKE @Prefix
            """, new { Prefix = key + "%" }, transaction, cancellationToken: token))).ToHashSet(StringComparer.Ordinal);

        const string insert = """
                              INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn", "ColorRank", "CreatedByUserId", "AppCreated")
                              SELECT @Key
                                   , @NameDe
                                   , @NameEn
                                   , COALESCE(max(s."ColorRank"), -1) + 1
                                   , @UserId
                                   , true
                              FROM "unshackled-word"."Speakers" s
                              RETURNING "Id", "Key", "NameDe", "NameEn", "ColorRank"
                              """;

        var speaker = await connection.QuerySingleAsync<SpeakerRow>(new CommandDefinition(insert,
            new { Key = SpeakerKey.Unique(key, taken), NameDe = nameDe, NameEn = nameEn, UserId = userId }, transaction, cancellationToken: token));
        await AuditAsync(connection, transaction, SpeakerCreatedAction, null, null, null, JsonSerializer.Serialize(speaker, Json), userId, token);
        return speaker;
    }

    private static string? AuditJson(IReadOnlyList<SpeakerTagChange> changes, Func<SpeakerTagChange, SpeakerTagValue?> side)
    {
        var words = changes.Where(c => side(c) is not null)
            .Select(c => new { c.LxxRefId, c.Position, c.Occurrence, side(c)!.SpeakerId, side(c)!.WordHash, side(c)!.Source })
            .ToList();
        return words.Count == 0 ? null : JsonSerializer.Serialize(words, Json);
    }

    private static Task AuditAsync(IDbConnection connection, IDbTransaction transaction, string action, int? bibleBookId, int? chapter, string? before,
        string? after, int? userId, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."SpeakerTagAudit" ("Action", "BibleBookId", "Chapter", "Before", "After", "UserId")
                           VALUES (@Action, @BibleBookId, @Chapter, @Before::jsonb, @After::jsonb, @UserId)
                           """;

        return connection.ExecuteAsync(new CommandDefinition(sql,
            new { Action = action, BibleBookId = bibleBookId, Chapter = chapter, Before = before, After = after, UserId = userId }, transaction,
            cancellationToken: token));
    }

    private static Task LockAsync(IDbConnection connection, IDbTransaction transaction, int key, CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(@Class, @Key)", new { Class = LockClass, Key = key }, transaction,
            cancellationToken: token));
}
