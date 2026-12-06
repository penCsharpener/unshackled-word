using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition.Coverage;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>
/// The coverage read of roadmap 0034.14: per lexicon language how many entries are confirmed with links, primitive, foreign, unknown, only proposed or unchecked,
/// and the check rows per source. Three small statements over the lexicon and the check table (about 25 ms on the dev DB, measured in 0034.1; the check table has no
/// index that would beat reading it whole). The static method takes the connection and transaction so the database tests can run it in a rolled-back transaction.
/// </summary>
public sealed class CompositionCoverageRepository
{
    private const string States = """
        SELECT l."LanguageId"
             , count(*)::int4 AS "Lexicon"
             , (count(*) FILTER (WHERE c."Outcome" = 'links'))::int4 AS "Links"
             , (count(*) FILTER (WHERE c."Outcome" = 'primitive'))::int4 AS "Primitive"
             , (count(*) FILTER (WHERE c."Outcome" = 'foreign'))::int4 AS "Foreign"
             , (count(*) FILTER (WHERE c."Outcome" = 'unknown'))::int4 AS "Unknown"
             , (count(*) FILTER (WHERE c."Key" IS NULL AND p."Key" IS NOT NULL))::int4 AS "Proposed"
             , (count(*) FILTER (WHERE c."Key" IS NULL AND p."Key" IS NULL))::int4 AS "Unchecked"
             , (count(*) FILTER (WHERE p."Key" IS NOT NULL))::int4 AS "OpenProposals"
        FROM "unshackled-word"."StepStrongsLexicon" l
            LEFT JOIN "unshackled-word"."StrongsCompositionChecks" c ON c."Key" = l."StrongsKey" AND c."Status" = 'confirmed'
            LEFT JOIN "unshackled-word"."StrongsCompositionChecks" p ON p."Key" = l."StrongsKey" AND p."Status" = 'proposed'
        GROUP BY l."LanguageId"
        """;

    private const string BySource = """
        SELECT l."LanguageId"
             , c."Status"
             , c."Source"
             , count(*)::int4 AS "Keys"
        FROM "unshackled-word"."StrongsCompositionChecks" c
            JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = c."Key"
        GROUP BY l."LanguageId", c."Status", c."Source"
        """;

    private const string Outside = """
        SELECT count(*)::int4
        FROM "unshackled-word"."StrongsCompositionChecks" c
        WHERE 1=1
            AND NOT EXISTS (
                SELECT 1
                FROM "unshackled-word"."StepStrongsLexicon" l
                WHERE l."StrongsKey" = c."Key"
            )
        """;

    private readonly IDbConnectionFactory _connectionFactory;

    public CompositionCoverageRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<CompositionCoverageResponse> GetAsync(CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await GetAsync(connection, null, token);
    }

    public static async Task<CompositionCoverageResponse> GetAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        var states = (await connection.QueryAsync<CompositionCoverageRow>(new CommandDefinition(States, transaction: transaction, cancellationToken: token))).ToList();
        var sources = (await connection.QueryAsync<CompositionCoverageSourceRow>(new CommandDefinition(BySource, transaction: transaction, cancellationToken: token))).ToList();
        var outside = await connection.ExecuteScalarAsync<int>(new CommandDefinition(Outside, transaction: transaction, cancellationToken: token));

        return CompositionCoverageBuilder.Build(states, sources, outside);
    }
}
