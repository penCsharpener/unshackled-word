using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;

namespace UnshackledWord.Infrastructure.StrongsGerman;

/// <summary>
/// Dapper access to <c>StrongsGermanTexts</c> (roadmap 0036, migration 0064). The static methods take a connection and transaction so the database tests can run them
/// inside a rolled-back transaction; the instance methods open their own connection.
/// </summary>
public sealed class StrongsGermanTextRepository : IStrongsGermanTextRepository
{
    private readonly IDbConnectionFactory _factory;

    public StrongsGermanTextRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<StrongsGermanTextDbo>> GetByKeysAsync(IReadOnlyCollection<string> keys, CancellationToken token = default)
    {
        if (keys.Count == 0)
        {
            return [];
        }

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ReadByKeysAsync(connection, null, keys, token);
    }

    public async Task<StrongsDictionaryEntry?> GetDictionaryEntryAsync(string key, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ReadDictionaryEntryAsync(connection, null, key, token);
    }

    public async Task UpsertProposalAsync(StrongsGermanTextProposal proposal, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        await UpsertProposalAsync(connection, null, proposal, token);
    }

    public async Task<bool> ApproveAsync(string key, string kind, int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var approved = await ApproveAsync(connection, transaction, key, kind, userId, token);
        transaction.Commit();

        return approved;
    }

    public async Task SaveHumanAsync(string key, string kind, string text, string? sourceHash, int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await SaveHumanAsync(connection, transaction, key, kind, text, sourceHash, userId, token);
        transaction.Commit();
    }

    public async Task<bool> DeleteProposalAsync(string key, string kind, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await DeleteProposalAsync(connection, null, key, kind, token);
    }

    public static async Task<IReadOnlyList<StrongsGermanTextDbo>> ReadByKeysAsync(IDbConnection connection, IDbTransaction? transaction, IReadOnlyCollection<string> keys,
        CancellationToken token = default)
    {
        var rows = await connection.QueryAsync<StrongsGermanTextDbo>(new CommandDefinition(StrongsGermanTextSql.ByKeys,
            new { Keys = keys.Distinct(StringComparer.Ordinal).ToArray() }, transaction, cancellationToken: token));

        return rows.ToList();
    }

    public static Task<StrongsDictionaryEntry?> ReadDictionaryEntryAsync(IDbConnection connection, IDbTransaction? transaction, string key, CancellationToken token = default) =>
        connection.QuerySingleOrDefaultAsync<StrongsDictionaryEntry?>(new CommandDefinition(StrongsGermanTextSql.DictionaryEntry, new { Key = key }, transaction,
            cancellationToken: token));

    public static Task UpsertProposalAsync(IDbConnection connection, IDbTransaction? transaction, StrongsGermanTextProposal proposal, CancellationToken token = default) =>
        connection.ExecuteAsync(new CommandDefinition(StrongsGermanTextSql.UpsertProposal, new
        {
            proposal.Key,
            proposal.Kind,
            proposal.Text,
            proposal.Source,
            proposal.SourceHash,
            proposal.Model,
            proposal.AgentRunId,
            proposal.UserId,
        }, transaction, cancellationToken: token));

    /// <summary>Deletes the approved row and turns the proposal into it; nothing happens (false) without a proposal.</summary>
    public static async Task<bool> ApproveAsync(IDbConnection connection, IDbTransaction transaction, string key, string kind, int userId, CancellationToken token = default)
    {
        var args = new { Key = key, Kind = kind, UserId = userId };
        var hasProposal = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(StrongsGermanTextSql.HasProposal, args, transaction, cancellationToken: token));
        if (!hasProposal)
        {
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition(StrongsGermanTextSql.DeleteApproved, args, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(StrongsGermanTextSql.ProposalToApproved, args, transaction, cancellationToken: token));

        return true;
    }

    public static async Task SaveHumanAsync(IDbConnection connection, IDbTransaction transaction, string key, string kind, string text, string? sourceHash, int userId,
        CancellationToken token = default)
    {
        var args = new { Key = key, Kind = kind, Text = text, SourceHash = sourceHash, UserId = userId };
        await connection.ExecuteAsync(new CommandDefinition(StrongsGermanTextSql.DeleteProposal, args, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(StrongsGermanTextSql.UpsertHumanApproved, args, transaction, cancellationToken: token));
    }

    public static async Task<bool> DeleteProposalAsync(IDbConnection connection, IDbTransaction? transaction, string key, string kind, CancellationToken token = default) =>
        await connection.ExecuteAsync(new CommandDefinition(StrongsGermanTextSql.DeleteProposal, new { Key = key, Kind = kind }, transaction, cancellationToken: token)) > 0;
}

/// <summary>The SQL of <see cref="StrongsGermanTextRepository"/>.</summary>
public static class StrongsGermanTextSql
{
    public const string ByKeys = """
                                 SELECT t."Key"
                                      , t."Kind"
                                      , t."Status"
                                      , t."Text"
                                      , t."Source"
                                      , t."SourceHash"
                                      , t."Model"
                                      , t."AgentRunId"
                                      , t."UserId"
                                      , t."UpdatedAt"
                                 FROM "unshackled-word"."StrongsGermanTexts" t
                                 WHERE 1=1
                                     AND t."Key" = ANY(@Keys)
                                 ORDER BY t."Key" COLLATE "C"
                                        , t."Kind" COLLATE "C"
                                        , t."Status" COLLATE "C"
                                 """;

    public const string DictionaryEntry = """
                                          SELECT d."Key"
                                               , d."Lemma"
                                               , d."Translit"
                                               , d."Derivation"
                                               , d."StrongsDef"
                                               , d."KjvDef"
                                          FROM "unshackled-word"."StrongsDictionary" d
                                          WHERE 1=1
                                              AND d."Key" = @Key
                                          """;

    public const string UpsertProposal = """
                                         INSERT INTO "unshackled-word"."StrongsGermanTexts" ("Key", "Kind", "Status", "Text", "Source", "SourceHash", "Model", "AgentRunId", "UserId", "UpdatedAt")
                                         VALUES (@Key, @Kind, 'proposed', @Text, @Source, @SourceHash, @Model, @AgentRunId, @UserId, now())
                                         ON CONFLICT ("Key", "Kind", "Status") DO UPDATE
                                             SET "Text"       = EXCLUDED."Text"
                                               , "Source"     = EXCLUDED."Source"
                                               , "SourceHash" = EXCLUDED."SourceHash"
                                               , "Model"      = EXCLUDED."Model"
                                               , "AgentRunId" = EXCLUDED."AgentRunId"
                                               , "UserId"     = EXCLUDED."UserId"
                                               , "UpdatedAt"  = now()
                                         """;

    public const string HasProposal = """
                                      SELECT EXISTS (SELECT 1
                                                     FROM "unshackled-word"."StrongsGermanTexts" t
                                                     WHERE 1=1
                                                         AND t."Key" = @Key
                                                         AND t."Kind" = @Kind
                                                         AND t."Status" = 'proposed')
                                      """;

    public const string DeleteApproved = """
                                         DELETE FROM "unshackled-word"."StrongsGermanTexts"
                                         WHERE 1=1
                                             AND "Key" = @Key
                                             AND "Kind" = @Kind
                                             AND "Status" = 'approved'
                                         """;

    // the AI model and run stay with the text; the approver becomes its user
    public const string ProposalToApproved = """
                                             UPDATE "unshackled-word"."StrongsGermanTexts"
                                             SET "Status"    = 'approved'
                                               , "UserId"    = @UserId
                                               , "UpdatedAt" = now()
                                             WHERE 1=1
                                                 AND "Key" = @Key
                                                 AND "Kind" = @Kind
                                                 AND "Status" = 'proposed'
                                             """;

    public const string DeleteProposal = """
                                         DELETE FROM "unshackled-word"."StrongsGermanTexts"
                                         WHERE 1=1
                                             AND "Key" = @Key
                                             AND "Kind" = @Kind
                                             AND "Status" = 'proposed'
                                         """;

    public const string UpsertHumanApproved = """
                                              INSERT INTO "unshackled-word"."StrongsGermanTexts" ("Key", "Kind", "Status", "Text", "Source", "SourceHash", "Model", "AgentRunId", "UserId", "UpdatedAt")
                                              VALUES (@Key, @Kind, 'approved', @Text, 'human', @SourceHash, NULL, NULL, @UserId, now())
                                              ON CONFLICT ("Key", "Kind", "Status") DO UPDATE
                                                  SET "Text"       = EXCLUDED."Text"
                                                    , "Source"     = 'human'
                                                    , "SourceHash" = EXCLUDED."SourceHash"
                                                    , "Model"      = NULL
                                                    , "AgentRunId" = NULL
                                                    , "UserId"     = EXCLUDED."UserId"
                                                    , "UpdatedAt"  = now()
                                              """;
}
