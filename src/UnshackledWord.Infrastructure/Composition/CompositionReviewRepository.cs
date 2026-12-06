using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>
/// Dapper reads and writes of the composition review and the human editor (roadmap 0034.13). Each write is one transaction over the links and the check row of one key;
/// the static methods take the connection and transaction so the database tests can run them inside a rolled-back transaction.
/// </summary>
public sealed class CompositionReviewRepository : ICompositionReviewRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public CompositionReviewRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<CompositionLexiconRow>> GetLexiconAsync(IReadOnlyCollection<string> keys, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await ReadLexiconAsync(connection, null, keys);
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetConfirmedGraphAsync(IReadOnlyCollection<string> from, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await ReadConfirmedGraphAsync(connection, null, from);
    }

    public async Task<CompositionLexiconText> GetLexiconTextAsync(string key, string? baseKey, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await connection.QuerySingleAsync<CompositionLexiconText>(new CommandDefinition(CompositionReviewSql.LexiconText, new { Key = key, BaseKey = baseKey }, cancellationToken: token));
    }

    public async Task<IReadOnlyList<StrongsCompositionEntry>> GetEntriesAsync(IReadOnlyCollection<string> keys, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await ReadEntriesAsync(connection, null, keys);
    }

    public async Task<CompositionProposalPage> ListProposedKeysAsync(int? languageId, int? runId, int skip, int take, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await ListProposedKeysAsync(connection, null, languageId, runId, skip, take);
    }

    public async Task<IReadOnlyList<string>> GetProposedKeysOfRunAsync(int runId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return (await connection.QueryAsync<string>(new CommandDefinition(CompositionReviewSql.ProposedKeysOfRun, new { RunId = runId }, cancellationToken: token))).ToList();
    }

    public async Task SaveHumanAsync(string key, CompositionPlan plan, int userId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await SaveHumanAsync(connection, transaction, key, plan, userId);
        transaction.Commit();
    }

    public async Task<CompositionMoveStatus> ConfirmAsync(string key, int userId, bool replaceHuman, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var status = await ConfirmAsync(connection, transaction, key, userId, replaceHuman);

        if (status == CompositionMoveStatus.Confirmed)
        {
            transaction.Commit();
        }
        else
        {
            transaction.Rollback();
        }

        return status;
    }

    public async Task<bool> RejectAsync(string key, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var rejected = await RejectAsync(connection, transaction, key);
        transaction.Commit();

        return rejected;
    }

    public static async Task<IReadOnlyList<CompositionLexiconRow>> ReadLexiconAsync(IDbConnection connection, IDbTransaction? transaction, IReadOnlyCollection<string> keys)
    {
        if (keys.Count == 0)
        {
            return [];
        }

        return (await connection.QueryAsync<CompositionLexiconRow>(CompositionReviewSql.Lexicon, new { Keys = keys.Distinct(StringComparer.Ordinal).ToArray() }, transaction)).ToList();
    }

    /// <summary>Parent to confirmed component keys of everything reachable from <paramref name="from"/> through confirmed links.</summary>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> ReadConfirmedGraphAsync(IDbConnection connection, IDbTransaction? transaction, IReadOnlyCollection<string> from)
    {
        if (from.Count == 0)
        {
            return new Dictionary<string, IReadOnlyList<string>>();
        }

        var edges = await connection.QueryAsync<(string ParentKey, string ComponentKey)>(CompositionReviewSql.ConfirmedGraph, new { Keys = from.Distinct(StringComparer.Ordinal).ToArray() }, transaction);

        return edges
            .GroupBy(e => e.ParentKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(e => e.ComponentKey).ToList(), StringComparer.Ordinal);
    }

    public static async Task<IReadOnlyList<StrongsCompositionEntry>> ReadEntriesAsync(IDbConnection connection, IDbTransaction? transaction, IReadOnlyCollection<string> keys)
    {
        if (keys.Count == 0)
        {
            return [];
        }

        var parameters = new { Keys = keys.Distinct(StringComparer.Ordinal).ToArray() };
        var links = (await connection.QueryAsync<StrongsCompositionLinkDbo>(CompositionReviewSql.LinksOfKeys, parameters, transaction)).ToLookup(l => l.ParentKey, StringComparer.Ordinal);
        var checks = (await connection.QueryAsync<StrongsCompositionCheckDbo>(CompositionReviewSql.ChecksOfKeys, parameters, transaction)).ToLookup(c => c.Key, StringComparer.Ordinal);

        return keys.Distinct(StringComparer.Ordinal).Select(k => new StrongsCompositionEntry(k, links[k].ToList(), checks[k].ToList())).ToList();
    }

    public static async Task<CompositionProposalPage> ListProposedKeysAsync(IDbConnection connection, IDbTransaction? transaction, int? languageId, int? runId, int skip, int take)
    {
        var parameters = new { LanguageId = languageId, RunId = runId, Skip = skip, Take = take };
        var total = await connection.ExecuteScalarAsync<int>(CompositionReviewSql.CountProposed, parameters, transaction);
        var keys = (await connection.QueryAsync<string>(CompositionReviewSql.ProposedKeys, parameters, transaction)).ToList();

        return new CompositionProposalPage(total, keys);
    }

    /// <summary>
    /// Replaces both sets of the key by the confirmed <c>human</c> set: the former confirmed set (any source) and a proposal go, the new check row and links are written with the user.
    /// </summary>
    public static async Task SaveHumanAsync(IDbConnection connection, IDbTransaction transaction, string key, CompositionPlan plan, int userId)
    {
        await connection.ExecuteAsync(CompositionReviewSql.DeleteLinks, new { Key = key }, transaction);
        await connection.ExecuteAsync(CompositionReviewSql.DeleteChecks, new { Key = key }, transaction);
        await connection.ExecuteAsync(CompositionReviewSql.InsertHumanCheck, new { Key = key, plan.Outcome, UserId = userId, plan.Note }, transaction);

        foreach (var part in plan.Parts)
        {
            await connection.ExecuteAsync(
                CompositionReviewSql.InsertHumanLink,
                new { Key = key, Position = (short)part.Position, part.ComponentKey, part.ComponentForm, part.Kind, part.Hedged, UserId = userId },
                transaction);
        }
    }

    /// <summary>
    /// Locks the key's check rows, then moves the proposed set over the confirmed one: the confirmed links and check go, the proposed rows become confirmed (source and run id stay,
    /// user and time are the reviewer's). A <c>human</c> confirmed set is only replaced with <paramref name="replaceHuman"/>.
    /// </summary>
    public static async Task<CompositionMoveStatus> ConfirmAsync(IDbConnection connection, IDbTransaction transaction, string key, int userId, bool replaceHuman)
    {
        var checks = (await connection.QueryAsync<(string Status, string Source)>(CompositionReviewSql.LockChecks, new { Key = key }, transaction)).ToList();

        if (!checks.Any(c => c.Status == StrongsComposition.Proposed))
        {
            return CompositionMoveStatus.NoProposal;
        }

        if (!replaceHuman && checks.Any(c => c.Status == StrongsComposition.Confirmed && c.Source == StrongsComposition.SourceHuman))
        {
            return CompositionMoveStatus.HumanProtected;
        }

        await connection.ExecuteAsync(CompositionReviewSql.DeleteConfirmedLinks, new { Key = key }, transaction);
        await connection.ExecuteAsync(CompositionReviewSql.DeleteConfirmedCheck, new { Key = key }, transaction);
        await connection.ExecuteAsync(CompositionReviewSql.PromoteLinks, new { Key = key, UserId = userId }, transaction);
        await connection.ExecuteAsync(CompositionReviewSql.PromoteCheck, new { Key = key, UserId = userId }, transaction);

        return CompositionMoveStatus.Confirmed;
    }

    /// <summary>Deletes the proposed links and the proposed check row; the confirmed rows stay.</summary>
    public static async Task<bool> RejectAsync(IDbConnection connection, IDbTransaction transaction, string key)
    {
        await connection.ExecuteAsync(CompositionReviewSql.DeleteProposedLinks, new { Key = key }, transaction);

        return await connection.ExecuteAsync(CompositionReviewSql.DeleteProposedCheck, new { Key = key }, transaction) > 0;
    }
}

/// <summary>The SQL of <see cref="CompositionReviewRepository"/>.</summary>
public static class CompositionReviewSql
{
    public const string Lexicon = """
                                  SELECT l."StrongsKey"   AS "Key"
                                       , l."LanguageId"
                                       , l."OriginalWord" AS "Word"
                                       , l."Transliteration"
                                       , l."Gloss"
                                  FROM "unshackled-word"."StepStrongsLexicon" l
                                  WHERE l."StrongsKey" = ANY(@Keys)
                                  """;

    // one row always: the subselects answer null when the key or the dictionary row is missing
    public const string LexiconText = """
                                      SELECT (SELECT l."Lexicon"
                                              FROM "unshackled-word"."StepStrongsLexicon" l
                                              WHERE l."StrongsKey" = @Key
                                              LIMIT 1) AS "Lexicon"
                                           , d."Derivation"
                                           , d."StrongsDef"
                                           , d."KjvDef"
                                      FROM (SELECT CAST(@BaseKey AS text) AS "Key") k
                                          LEFT JOIN "unshackled-word"."StrongsDictionary" d ON d."Key" = k."Key"
                                      """;

    // UNION (not UNION ALL) drops repeated edges, so the recursion ends even when the data holds a cycle
    public const string ConfirmedGraph = """
                                         WITH RECURSIVE reach ("ParentKey", "ComponentKey") AS
                                         (
                                             SELECT k."ParentKey"
                                                  , k."ComponentKey"
                                             FROM "unshackled-word"."StrongsCompositionLinks" k
                                             WHERE 1=1
                                                 AND k."Status" = 'confirmed'
                                                 AND k."ComponentKey" IS NOT NULL
                                                 AND k."ParentKey" = ANY(@Keys)
                                             UNION
                                             SELECT k."ParentKey"
                                                  , k."ComponentKey"
                                             FROM "unshackled-word"."StrongsCompositionLinks" k
                                                 JOIN reach r ON r."ComponentKey" = k."ParentKey"
                                             WHERE 1=1
                                                 AND k."Status" = 'confirmed'
                                                 AND k."ComponentKey" IS NOT NULL
                                         )
                                         SELECT "ParentKey"
                                              , "ComponentKey"
                                         FROM reach
                                         """;

    public const string LinksOfKeys = """
                                      SELECT l."ParentKey"
                                           , l."Status"
                                           , l."Position"
                                           , l."ComponentKey"
                                           , l."ComponentForm"
                                           , l."Kind"
                                           , l."Hedged"
                                           , l."Source"
                                           , l."AgentRunId"
                                           , l."UserId"
                                           , l."UpdatedAt"
                                      FROM "unshackled-word"."StrongsCompositionLinks" l
                                      WHERE 1=1
                                          AND l."ParentKey" = ANY(@Keys)
                                      ORDER BY l."ParentKey", l."Status", l."Position"
                                      """;

    public const string ChecksOfKeys = """
                                       SELECT c."Key"
                                            , c."Status"
                                            , c."Outcome"
                                            , c."Source"
                                            , c."AgentRunId"
                                            , c."UserId"
                                            , c."Note"
                                            , c."UpdatedAt"
                                       FROM "unshackled-word"."StrongsCompositionChecks" c
                                       WHERE 1=1
                                           AND c."Key" = ANY(@Keys)
                                       ORDER BY c."Key", c."Status"
                                       """;

    // the language filter is on the lexicon row; a proposal whose key left the lexicon only shows without a language filter
    public const string CountProposed = """
                                        SELECT count(*)::int
                                        FROM "unshackled-word"."StrongsCompositionChecks" p
                                            LEFT JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = p."Key"
                                        WHERE 1=1
                                            AND p."Status" = 'proposed'
                                            AND (@LanguageId::int4 IS NULL OR l."LanguageId" = @LanguageId::int4)
                                            AND (@RunId::int4 IS NULL OR p."AgentRunId" = @RunId::int4)
                                        """;

    public const string ProposedKeys = """
                                       SELECT p."Key"
                                       FROM "unshackled-word"."StrongsCompositionChecks" p
                                           LEFT JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = p."Key"
                                       WHERE 1=1
                                           AND p."Status" = 'proposed'
                                           AND (@LanguageId::int4 IS NULL OR l."LanguageId" = @LanguageId::int4)
                                           AND (@RunId::int4 IS NULL OR p."AgentRunId" = @RunId::int4)
                                       ORDER BY p."Key"
                                       OFFSET @Skip
                                       LIMIT @Take
                                       """;

    public const string ProposedKeysOfRun = """
                                            SELECT p."Key"
                                            FROM "unshackled-word"."StrongsCompositionChecks" p
                                            WHERE 1=1
                                                AND p."Status" = 'proposed'
                                                AND p."AgentRunId" = @RunId
                                            ORDER BY p."Key"
                                            """;

    public const string DeleteLinks = """
                                      DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @Key
                                      """;

    public const string DeleteChecks = """
                                       DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @Key
                                       """;

    public const string InsertHumanCheck = """
                                           INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "AgentRunId", "UserId", "Note", "UpdatedAt")
                                           VALUES (@Key, 'confirmed', @Outcome, 'human', NULL, @UserId, @Note, now())
                                           """;

    public const string InsertHumanLink = """
                                          INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Hedged", "Source", "AgentRunId", "UserId", "UpdatedAt")
                                          VALUES (@Key, 'confirmed', @Position, @ComponentKey, @ComponentForm, @Kind, @Hedged, 'human', NULL, @UserId, now())
                                          """;

    // FOR UPDATE: two reviewers (or a bulk and a click) confirming the same key wait for each other
    public const string LockChecks = """
                                     SELECT c."Status"
                                          , c."Source"
                                     FROM "unshackled-word"."StrongsCompositionChecks" c
                                     WHERE 1=1
                                         AND c."Key" = @Key
                                     FOR UPDATE
                                     """;

    public const string DeleteConfirmedLinks = """
                                               DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @Key AND "Status" = 'confirmed'
                                               """;

    public const string DeleteConfirmedCheck = """
                                               DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @Key AND "Status" = 'confirmed'
                                               """;

    public const string PromoteLinks = """
                                       UPDATE "unshackled-word"."StrongsCompositionLinks"
                                       SET "Status"    = 'confirmed'
                                         , "UserId"    = @UserId
                                         , "UpdatedAt" = now()
                                       WHERE 1=1
                                           AND "ParentKey" = @Key
                                           AND "Status" = 'proposed'
                                       """;

    public const string PromoteCheck = """
                                       UPDATE "unshackled-word"."StrongsCompositionChecks"
                                       SET "Status"    = 'confirmed'
                                         , "UserId"    = @UserId
                                         , "UpdatedAt" = now()
                                       WHERE 1=1
                                           AND "Key" = @Key
                                           AND "Status" = 'proposed'
                                       """;

    public const string DeleteProposedLinks = """
                                              DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @Key AND "Status" = 'proposed'
                                              """;

    public const string DeleteProposedCheck = """
                                              DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @Key AND "Status" = 'proposed'
                                              """;
}
