using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.StrongsGerman;

/// <summary>Dapper access of the bulk translation run of roadmap 0036.2: the selection of entries without German text, and the run report.</summary>
public sealed class StrongsGermanRunRepository
{
    // Entries (STEP lexicon rows) with English text and no German row of any status for at least one of lexicon, derivation, strongsDef (the dictionary row is the base key
    // without letter). Most frequent first (occurrences of the stats snapshot); entries a former run rejected are left out unless asked for.
    private const string SelectCandidates = """
        SELECT l."StrongsKey"                       AS "Key"
             , l."Lexicon"
             , b."Base"                             AS "DictionaryKey"
             , d."Derivation"
             , d."StrongsDef"
             , EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = l."StrongsKey" AND g."Kind" = 'lexicon')    AS "HasLexicon"
             , EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = b."Base" AND g."Kind" = 'derivation')       AS "HasDerivation"
             , EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = b."Base" AND g."Kind" = 'strongsDef')       AS "HasStrongsDef"
             , COALESCE(st."Occurrences", 0)::int8 AS "Occurrences"
        FROM "unshackled-word"."StepStrongsLexicon" l
            CROSS JOIN LATERAL (SELECT substring(l."StrongsKey" FROM '^[GH][0-9]+') AS "Base") b
            LEFT JOIN "unshackled-word"."StrongsDictionary" d ON d."Key" = b."Base"
            LEFT JOIN "unshackled-word"."StatsStrongs" st ON st."Lang" = left(l."StrongsKey", 1) AND st."StrongsKey" = l."StrongsKey"
        WHERE 1=1
            AND
            (
                (NULLIF(btrim(l."Lexicon"), '') IS NOT NULL
                    AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = l."StrongsKey" AND g."Kind" = 'lexicon'))
                OR (NULLIF(btrim(d."Derivation"), '') IS NOT NULL
                    AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = b."Base" AND g."Kind" = 'derivation'))
                OR (NULLIF(btrim(d."StrongsDef"), '') IS NOT NULL
                    AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = b."Base" AND g."Kind" = 'strongsDef'))
            )
            AND (@IncludeRejected OR NOT EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanRunItems" i WHERE i."Key" = l."StrongsKey"))
        ORDER BY COALESCE(st."Occurrences", 0) DESC
               , l."StrongsKey" COLLATE "C"
        LIMIT @Limit
        OFFSET @Offset
        """;

    private const string UpsertItem = """
        INSERT INTO "unshackled-word"."StrongsGermanRunItems" ("AgentRunId", "Key", "Kind", "Reason")
        VALUES (@RunId, @Key, @Kind, @Reason)
        ON CONFLICT ("AgentRunId", "Key", "Kind") DO UPDATE
            SET "Reason" = EXCLUDED."Reason", "CreatedAt" = now()
        """;

    private const string SelectItems = """
        SELECT i."Key", i."Kind", i."Reason"
        FROM "unshackled-word"."StrongsGermanRunItems" i
        WHERE i."AgentRunId" = @RunId
        ORDER BY i."Key" COLLATE "C", i."Kind"
        """;

    private const string SelectProposals = """
        SELECT t."Key", t."Kind", t."Text"
        FROM "unshackled-word"."StrongsGermanTexts" t
        WHERE t."AgentRunId" = @RunId AND t."Status" = 'proposed'
        ORDER BY t."Key" COLLATE "C", t."Kind"
        """;

    // Progress per kind: the translatable texts as the candidate query sees them (lexicon per entry key; derivation and strongsDef per dictionary base key that a
    // lexicon entry refers to), split by their state. Run items carry the lexicon key of the asked entry, so dictionary kinds map back to its base key.
    private const string SelectProgress = """
        WITH "Translatable" AS
        (
            SELECT l."StrongsKey" AS "Key", 'lexicon' AS "Kind"
            FROM "unshackled-word"."StepStrongsLexicon" l
            WHERE NULLIF(btrim(l."Lexicon"), '') IS NOT NULL
            UNION ALL
            SELECT d."Key", k."Kind"
            FROM "unshackled-word"."StrongsDictionary" d
                CROSS JOIN LATERAL (VALUES ('derivation', d."Derivation"), ('strongsDef', d."StrongsDef")) k ("Kind", "Text")
            WHERE 1=1
                AND NULLIF(btrim(k."Text"), '') IS NOT NULL
                AND EXISTS (SELECT 1 FROM "unshackled-word"."StepStrongsLexicon" l WHERE substring(l."StrongsKey" FROM '^[GH][0-9]+') = d."Key")
        )
        , "Rejected" AS
        (
            SELECT DISTINCT CASE WHEN i."Kind" = 'lexicon' THEN i."Key" ELSE substring(i."Key" FROM '^[GH][0-9]+') END AS "Key"
                 , i."Kind"
            FROM "unshackled-word"."StrongsGermanRunItems" i
        )
        SELECT t."Kind"
             , count(*)::int4                                                                       AS "Translatable"
             , count(*) FILTER (WHERE s."Approved")::int4                                          AS "Approved"
             , count(*) FILTER (WHERE NOT s."Approved" AND s."Proposed")::int4                     AS "Proposed"
             , count(*) FILTER (WHERE NOT s."Approved" AND NOT s."Proposed" AND r."Key" IS NOT NULL)::int4 AS "Rejected"
        FROM "Translatable" t
            CROSS JOIN LATERAL
            (
                SELECT EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = t."Key" AND g."Kind" = t."Kind" AND g."Status" = 'approved') AS "Approved"
                     , EXISTS (SELECT 1 FROM "unshackled-word"."StrongsGermanTexts" g WHERE g."Key" = t."Key" AND g."Kind" = t."Kind" AND g."Status" = 'proposed') AS "Proposed"
            ) s
            LEFT JOIN "Rejected" r ON r."Key" = t."Key" AND r."Kind" = t."Kind"
        GROUP BY t."Kind"
        """;

    private readonly IDbConnectionFactory _connectionFactory;

    public StrongsGermanRunRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>One page of candidates in run order (<paramref name="offset"/> rows skipped).</summary>
    public async Task<IReadOnlyList<StrongsGermanCandidate>> SelectCandidatesAsync(int offset, int limit, bool includeRejected, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<StrongsGermanCandidate>(new CommandDefinition(SelectCandidates, new { Offset = offset, Limit = limit, IncludeRejected = includeRejected }, cancellationToken: token));

        return rows.ToList();
    }

    /// <summary>
    /// The plans of a run: up to <paramref name="limit"/> entries with texts to ask (<see cref="StrongsGermanBatch.PlanPagedAsync"/>). Candidates without anything to
    /// ask (lexicon text empty after cleaning, dictionary row taken by an earlier variant) are paged past instead of filling the run, so they never block it.
    /// </summary>
    public Task<List<StrongsGermanEntryPlan>> PlanAsync(int limit, bool includeRejected, CancellationToken token = default) =>
        StrongsGermanBatch.PlanPagedAsync((offset, count, ct) => SelectCandidatesAsync(offset, count, includeRejected, ct), limit, StrongsGermanBatch.PageSize(limit), token);

    /// <summary>Progress of the German texts per kind and in total (roadmap 0036.2, Wartung tab "Strong-Texte").</summary>
    public async Task<StrongsGermanProgressResponse> GetProgressAsync(CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<StrongsGermanProgressRow>(new CommandDefinition(SelectProgress, cancellationToken: token));

        return StrongsGermanProgress.Build(rows);
    }

    public async Task SetItemAsync(int runId, string key, string kind, string reason, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(UpsertItem, new { RunId = runId, Key = key, Kind = kind, Reason = reason }, cancellationToken: token));
    }

    public async Task<StrongsGermanRunReportResponse> GetReportAsync(int runId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var items = (await connection.QueryAsync<StrongsGermanRunItem>(new CommandDefinition(SelectItems, new { RunId = runId }, cancellationToken: token))).ToList();
        var proposals = (await connection.QueryAsync<StrongsGermanRunProposal>(new CommandDefinition(SelectProposals, new { RunId = runId }, cancellationToken: token))).ToList();

        return new StrongsGermanRunReportResponse { RunId = runId, Proposed = proposals.Count, Rejected = items.Count, Proposals = proposals, Items = items };
    }
}
