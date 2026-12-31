using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Lxx;
using UnshackledWord.Infrastructure.Notes;
using UnshackledWord.Infrastructure.PrintLayouts;
using UnshackledWord.Infrastructure.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;
using UnshackledWord.Infrastructure.TskCuration;

namespace UnshackledWord.Infrastructure.Dashboard;

/// <summary>
/// Open items per review queue in one query (roadmap 0046.3). Each number is what the linked page shows: the filters and, for "LXX prüfen",
/// the whole page query are shared with the page's repository. The joins to <c>Users</c> and <c>PrintLayouts</c> of the lists are left out: foreign keys make them lossless.
/// </summary>
public sealed class OpenCountsRepository : IOpenCountsRepository
{
    private const string Sql = $"""
                                SELECT (SELECT count(*)::int4
                                        FROM "unshackled-word"."AgentVerseProposals" p
                                        WHERE p."Status" = 'open') AS "Agent"
                                     , (SELECT COALESCE(sum(c."OpenUnits"), 0)::int4
                                        FROM ({LxxReviewSql.ChapterCounts}) c) AS "Lxx"
                                     , (SELECT count(*)::int4
                                        FROM "unshackled-word"."Notes" n
                                        WHERE {NoteSql.ReviewPendingWhere}) AS "Notes"
                                     , (SELECT count(*)::int4
                                        FROM "unshackled-word"."SpeakerTagProposals" p
                                        WHERE {SpeakerProposalRepository.PendingWhere})
                                     + (SELECT count(*)::int4
                                        FROM "unshackled-word"."SpeakerRunItems" i
                                        WHERE {SpeakerReviewRepository.PendingWhere}) AS "Speakers"
                                     , (SELECT count(*)::int4
                                        FROM "unshackled-word"."TskCurationProposals" p
                                        WHERE {TskCurationProposalRepository.PendingWhere}) AS "Tsk"
                                     , (SELECT count(*)::int4
                                        FROM "unshackled-word"."PrintLayoutProposals" p
                                        WHERE {PrintLayoutRepository.PendingWhere}) AS "PrintLayouts"
                                """;

    private readonly IDbConnectionFactory _factory;

    public OpenCountsRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<OpenCountsResponse> GetAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetAsync(connection, null, token);
    }

    public static async Task<OpenCountsResponse> GetAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default) =>
        await connection.QuerySingleAsync<OpenCountsResponse>(new CommandDefinition(Sql, transaction: transaction, cancellationToken: token));
}
