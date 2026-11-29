using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.AiKeys;

/// <summary>Table <c>UserAiKeys</c> (migration 0060). Only <c>GetSealedAsync</c> (roadmap 0032.4) may select nonce, ciphertext and tag.</summary>
public sealed class AiKeyRepository : IAiKeyRepository, IAiKeyRotationRepository
{
    private readonly IDbConnectionFactory _factory;
    private readonly IAdminLogRepository _adminLog;

    public AiKeyRepository(IDbConnectionFactory factory, IAdminLogRepository adminLog)
    {
        _factory = factory;
        _adminLog = adminLog;
    }

    public async Task<IReadOnlyList<AiKeyRecord>> ListForUserAsync(int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<AiKeyRecord>(new CommandDefinition(AiKeySql.ListForUser, new { UserId = userId }, cancellationToken: token))).ToList();
    }

    public async Task<AiKeyUpsertResult> UpsertAsync(AiKeyUpsert upsert, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var replaced = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(AiKeySql.Upsert, new
        {
            upsert.UserId,
            upsert.Profile,
            upsert.Kind,
            upsert.Host,
            MasterKeyId = upsert.Sealed.KeyId,
            upsert.Sealed.Nonce,
            upsert.Sealed.Ciphertext,
            upsert.Sealed.Tag,
            upsert.Last4,
        }, transaction, cancellationToken: token));
        var record = await connection.QuerySingleAsync<AiKeyRecord>(new CommandDefinition(AiKeySql.GetOne, new { upsert.UserId, upsert.Profile }, transaction, cancellationToken: token));
        await _adminLog.AppendAsync(new AdminLogEntry(upsert.UserId, AdminLogActions.AiKeySet, upsert.UserId, null, AiKeyAudit.SetDetails(upsert.Profile, replaced)), transaction, token);
        transaction.Commit();
        return new AiKeyUpsertResult(record, replaced);
    }

    public async Task<bool> DeleteAsync(int userId, string profile, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var deleted = await connection.ExecuteAsync(new CommandDefinition(AiKeySql.Delete, new { UserId = userId, Profile = profile }, transaction, cancellationToken: token));

        if (deleted == 0)
        {
            transaction.Rollback();
            return false;
        }

        await _adminLog.AppendAsync(new AdminLogEntry(userId, AdminLogActions.AiKeyRemoved, userId, null, AiKeyAudit.RemoveDetails(profile)), transaction, token);
        transaction.Commit();
        return true;
    }

    public async Task<StoredAiKey?> GetSealedAsync(int userId, string profile, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var row = await connection.QuerySingleOrDefaultAsync<SealedRow>(new CommandDefinition(AiKeySql.GetSealed, new { UserId = userId, Profile = profile }, cancellationToken: token));

        return row is null ? null : new StoredAiKey(row.ToRecord(), new SealedAiKey(row.MasterKeyId, row.Nonce, row.Ciphertext, row.Tag));
    }

    public async Task<AiKeyOwner?> GetOwnerAsync(int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleOrDefaultAsync<AiKeyOwner>(new CommandDefinition(AiKeySql.GetOwner, new { UserId = userId }, cancellationToken: token));
    }

    public async Task<DateTime?> GetUpdatedAtAsync(int keyId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition(AiKeySql.GetUpdatedAt, new { Id = keyId }, cancellationToken: token));
    }

    public async Task MarkUsedAsync(int keyId, DateTime updatedAt, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(AiKeySql.MarkUsed, new { Id = keyId, UpdatedAt = updatedAt }, cancellationToken: token));
    }

    public async Task MarkFailedAsync(int keyId, DateTime updatedAt, string failure, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(AiKeySql.MarkFailed, new { Id = keyId, UpdatedAt = updatedAt, Failure = failure }, cancellationToken: token));
    }

    public async Task<DateTime?> SetAccountModelsAsync(int keyId, DateTime updatedAt, string modelsJson, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition(AiKeySql.SetAccountModels, new { Id = keyId, UpdatedAt = updatedAt, Models = modelsJson }, cancellationToken: token));
    }

    public async Task<IReadOnlyList<AiKeyMasterKeyCount>> CountByMasterKeyAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<AiKeyMasterKeyCount>(new CommandDefinition(AiKeySql.CountByMasterKey, cancellationToken: token))).ToList();
    }

    public async Task<IReadOnlyList<AiKeyHolderRow>> ListHoldersAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<AiKeyHolderRow>(new CommandDefinition(AiKeySql.ListHolders, cancellationToken: token))).ToList();
    }

    public async Task<IReadOnlyList<StoredAiKey>> ListSealedNotOnAsync(string activeKeyId, int afterId, int limit, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<SealedRow>(new CommandDefinition(AiKeySql.ListSealedNotOn, new { ActiveKeyId = activeKeyId, AfterId = afterId, Limit = limit }, cancellationToken: token));
        return rows.Select(r => new StoredAiKey(r.ToRecord(), new SealedAiKey(r.MasterKeyId, r.Nonce, r.Ciphertext, r.Tag))).ToList();
    }

    public async Task<int> RewrapBatchAsync(IReadOnlyList<AiKeyRewrap> batch, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var written = 0;
        foreach (var row in batch)
        {
            written += await connection.ExecuteAsync(new CommandDefinition(AiKeySql.Rewrap, new
            {
                row.Id,
                row.OldKeyId,
                row.OldNonce,
                row.UpdatedAt,
                MasterKeyId = row.Sealed.KeyId,
                row.Sealed.Nonce,
                row.Sealed.Ciphertext,
                row.Sealed.Tag,
            }, transaction, cancellationToken: token));
        }

        transaction.Commit();
        return written;
    }

    /// <summary>
    /// Deletes every key of a user inside the caller's transaction (deactivation, loss of the last write role) and returns the profile
    /// names, so the caller can log them. Writes no admin log row itself. Static so the user administration needs no extra dependency.
    /// </summary>
    public static async Task<IReadOnlyList<string>> DeleteForUserAsync(IDbTransaction transaction, int userId, CancellationToken token = default) =>
        (await transaction.Connection!.QueryAsync<string>(new CommandDefinition(AiKeySql.DeleteForUser, new { UserId = userId }, transaction, cancellationToken: token))).ToList();

    private sealed class SealedRow
    {
        public int Id { get; init; }
        public int UserId { get; init; }
        public string Profile { get; init; } = string.Empty;
        public string Kind { get; init; } = string.Empty;
        public string Host { get; init; } = string.Empty;
        public string MasterKeyId { get; init; } = string.Empty;
        public string Last4 { get; init; } = string.Empty;
        public DateTime CreatedAt { get; init; }
        public DateTime UpdatedAt { get; init; }
        public DateTime? LastUsedAt { get; init; }
        public DateTime? LastFailedAt { get; init; }
        public string? LastFailure { get; init; }
        public string? AccountModelsJson { get; init; }
        public DateTime? ModelsCheckedAt { get; init; }
        public byte[] Nonce { get; init; } = [];
        public byte[] Ciphertext { get; init; } = [];
        public byte[] Tag { get; init; } = [];

        public AiKeyRecord ToRecord() => new()
        {
            Id = Id,
            UserId = UserId,
            Profile = Profile,
            Kind = Kind,
            Host = Host,
            MasterKeyId = MasterKeyId,
            Last4 = Last4,
            CreatedAt = CreatedAt,
            UpdatedAt = UpdatedAt,
            LastUsedAt = LastUsedAt,
            LastFailedAt = LastFailedAt,
            LastFailure = LastFailure,
            AccountModelsJson = AccountModelsJson,
            ModelsCheckedAt = ModelsCheckedAt,
        };
    }
}

public static class AiKeySql
{
    /// <summary>Metadata columns only; never "Nonce", "Ciphertext" or "Tag".</summary>
    private const string MetadataColumns = """
                                           k."Id"
                                                , k."UserId"
                                                , k."Profile"
                                                , k."Kind"
                                                , k."Host"
                                                , k."MasterKeyId"
                                                , k."Last4"
                                                , k."CreatedAt"
                                                , k."UpdatedAt"
                                                , k."LastUsedAt"
                                                , k."LastFailedAt"
                                                , k."LastFailure"
                                                , k."AccountModels"::text AS "AccountModelsJson"
                                                , k."ModelsCheckedAt"
                                           """;

    public const string ListForUser = $"""
                                       SELECT {MetadataColumns}
                                       FROM "unshackled-word"."UserAiKeys" k
                                       WHERE 1=1
                                           AND k."UserId" = @UserId
                                       ORDER BY k."Profile"
                                       """;

    /// <summary>Returns true when an existing row was replaced (<c>xmax</c> is set on an updated row only).</summary>
    public const string Upsert = """
                                 INSERT INTO "unshackled-word"."UserAiKeys"
                                 ("UserId", "Profile", "Kind", "Host", "MasterKeyId", "Nonce", "Ciphertext", "Tag", "Last4")
                                 VALUES (@UserId, @Profile, @Kind, @Host, @MasterKeyId, @Nonce, @Ciphertext, @Tag, @Last4)
                                 ON CONFLICT ("UserId", "Profile") DO UPDATE
                                     SET "Kind"            = EXCLUDED."Kind"
                                         , "Host"            = EXCLUDED."Host"
                                         , "MasterKeyId"     = EXCLUDED."MasterKeyId"
                                         , "Nonce"           = EXCLUDED."Nonce"
                                         , "Ciphertext"      = EXCLUDED."Ciphertext"
                                         , "Tag"             = EXCLUDED."Tag"
                                         , "Last4"           = EXCLUDED."Last4"
                                         , "UpdatedAt"       = now()
                                         , "LastUsedAt"      = NULL
                                         , "LastFailedAt"    = NULL
                                         , "LastFailure"     = NULL
                                         , "AccountModels"   = NULL
                                         , "ModelsCheckedAt" = NULL
                                 RETURNING (xmax <> 0)
                                 """;

    public const string GetOne = $"""
                                  SELECT {MetadataColumns}
                                  FROM "unshackled-word"."UserAiKeys" k
                                  WHERE 1=1
                                      AND k."UserId" = @UserId
                                      AND k."Profile" = @Profile
                                  """;

    /// <summary>The only query that selects nonce, ciphertext and tag (the run executor's key resolver).</summary>
    public const string GetSealed = $"""
                                     SELECT {MetadataColumns}
                                          , k."Nonce"
                                          , k."Ciphertext"
                                          , k."Tag"
                                     FROM "unshackled-word"."UserAiKeys" k
                                     WHERE 1=1
                                         AND k."UserId" = @UserId
                                         AND k."Profile" = @Profile
                                     """;

    public const string GetOwner = """
                                   SELECT u."Id" AS "UserId"
                                        , u."DisplayName"
                                        , (u."DeactivatedAt" IS NULL
                                           AND EXISTS (SELECT 1
                                                       FROM "unshackled-word"."UserRoles" r
                                                       WHERE 1=1
                                                           AND r."UserId" = u."Id"
                                                           AND r."Role" = 'admin')) AS "IsActiveAdmin"
                                   FROM "unshackled-word"."Users" u
                                   WHERE 1=1
                                       AND u."Id" = @UserId
                                   """;

    public const string GetUpdatedAt = """
                                       SELECT k."UpdatedAt"
                                       FROM "unshackled-word"."UserAiKeys" k
                                       WHERE 1=1
                                           AND k."Id" = @Id
                                       """;

    /// <summary>At most one write a minute per row; a row in a failure state is always cleared. A replaced row (newer <c>UpdatedAt</c>) is left alone.</summary>
    public const string MarkUsed = """
                                   UPDATE "unshackled-word"."UserAiKeys"
                                   SET "LastUsedAt"     = now()
                                       , "LastFailedAt" = NULL
                                       , "LastFailure"  = NULL
                                   WHERE 1=1
                                       AND "Id" = @Id
                                       AND "UpdatedAt" = @UpdatedAt
                                       AND ("LastUsedAt" IS NULL
                                            OR "LastUsedAt" < now() - interval '1 minute'
                                            OR "LastFailure" IS NOT NULL)
                                   """;

    public const string MarkFailed = """
                                     UPDATE "unshackled-word"."UserAiKeys"
                                     SET "LastFailure"    = @Failure
                                         , "LastFailedAt" = now()
                                     WHERE 1=1
                                         AND "Id" = @Id
                                         AND "UpdatedAt" = @UpdatedAt
                                     """;

    /// <summary>A successful key test: the account's tags, the check time, and a <c>rejected</c> state cleared (other failures stay).</summary>
    public const string SetAccountModels = """
                                           UPDATE "unshackled-word"."UserAiKeys"
                                           SET "AccountModels"     = CAST(@Models AS jsonb)
                                               , "ModelsCheckedAt" = now()
                                               , "LastFailedAt"    = CASE WHEN "LastFailure" = 'rejected' THEN NULL ELSE "LastFailedAt" END
                                               , "LastFailure"     = CASE WHEN "LastFailure" = 'rejected' THEN NULL ELSE "LastFailure" END
                                           WHERE 1=1
                                               AND "Id" = @Id
                                               AND "UpdatedAt" = @UpdatedAt
                                           RETURNING "ModelsCheckedAt"
                                           """;

    public const string Delete = """
                                 DELETE FROM "unshackled-word"."UserAiKeys"
                                 WHERE 1=1
                                     AND "UserId" = @UserId
                                     AND "Profile" = @Profile
                                 """;

    public const string CountByMasterKey = """
                                           SELECT k."MasterKeyId"
                                                , count(*)::int4 AS "Rows"
                                           FROM "unshackled-word"."UserAiKeys" k
                                           GROUP BY k."MasterKeyId"
                                           ORDER BY k."MasterKeyId"
                                           """;

    /// <summary>Names, profiles and master key ids only; never <c>Last4</c> or key material.</summary>
    public const string ListHolders = """
                                      SELECT k."UserId"
                                           , u."DisplayName"
                                           , k."Profile"
                                           , k."MasterKeyId"
                                      FROM "unshackled-word"."UserAiKeys" k
                                          INNER JOIN "unshackled-word"."Users" u ON u."Id" = k."UserId"
                                      ORDER BY u."DisplayName", k."UserId", k."Profile"
                                      """;

    /// <summary>The rewrap's read (roadmap 0032.9): sealed rows not on the active key id, keyset-paged by id.</summary>
    public const string ListSealedNotOn = $"""
                                           SELECT {MetadataColumns}
                                                , k."Nonce"
                                                , k."Ciphertext"
                                                , k."Tag"
                                           FROM "unshackled-word"."UserAiKeys" k
                                           WHERE 1=1
                                               AND k."MasterKeyId" <> @ActiveKeyId
                                               AND k."Id" > @AfterId
                                           ORDER BY k."Id"
                                           LIMIT @Limit
                                           """;

    /// <summary>
    /// Only while the row is still the one that was read (old key id, nonce and <c>UpdatedAt</c>): a concurrent save or rewrap wins.
    /// <c>UpdatedAt</c> stays, so a running run's version check still matches (the key itself did not change).
    /// </summary>
    public const string Rewrap = """
                                 UPDATE "unshackled-word"."UserAiKeys"
                                 SET "MasterKeyId"  = @MasterKeyId
                                     , "Nonce"      = @Nonce
                                     , "Ciphertext" = @Ciphertext
                                     , "Tag"        = @Tag
                                 WHERE 1=1
                                     AND "Id" = @Id
                                     AND "MasterKeyId" = @OldKeyId
                                     AND "Nonce" = @OldNonce
                                     AND "UpdatedAt" = @UpdatedAt
                                 """;

    public const string DeleteForUser = """
                                        DELETE FROM "unshackled-word"."UserAiKeys"
                                        WHERE 1=1
                                            AND "UserId" = @UserId
                                        RETURNING "Profile"
                                        """;
}
