using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;

namespace UnshackledWord.Infrastructure.Speakers.AiRun;

/// <summary>
/// Dapper access to the review of <c>SpeakerRunItems</c> (roadmap 0041.8c). Accept and change write through
/// <see cref="SpeakerTagRepository.ApplyAsync(IDbConnection, IDbTransaction, SpeakerTagWrite, IReadOnlyCollection{int}, Func{IReadOnlyList{SpeakerStepValueRow}, IReadOnlyList{SpeakerTagChange}?}, CancellationToken)"/>
/// in the same transaction. The chapter lock is always taken before the row lock. The static methods run on a given transaction.
/// </summary>
public sealed class SpeakerReviewRepository : ISpeakerReviewRepository
{
    public const string AcceptAction = "ai_accepted";

    private const string Select = """
                                  SELECT i."Id"
                                       , i."AgentRunId"
                                       , r."Model"
                                       , i."BibleBookId"
                                       , i."Chapter"
                                       , i."Kind"
                                       , i."SpeakerId"
                                       , i."Name"
                                       , i."Confidence"
                                       , i."Reason"
                                       , i."Words"::text "Words"
                                       , i."BaseHash"
                                       , i."State"
                                       , i."FinalSpeakerId"
                                       , i."CreatedAt"
                                       , i."DecidedAt"
                                       , d."DisplayName" "DecidedByDisplayName"
                                  FROM "unshackled-word"."SpeakerRunItems" i
                                      LEFT JOIN "unshackled-word"."AgentRuns" r ON r."Id" = i."AgentRunId"
                                      LEFT JOIN "unshackled-word"."Users" d ON d."Id" = i."DecidedByUserId"
                                  """;

    /// <summary>Open AI suggestions (alias <c>i</c>), as listed on "Sprecher prüfen" and counted on the dashboard (roadmap 0046.3).</summary>
    internal const string PendingWhere = """i."State" = 'pending'""";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IDbConnectionFactory _factory;

    public SpeakerReviewRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<SpeakerRunItemRecord?> GetAsync(int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await GetAsync(connection, null, id, token);
    }

    public async Task<(IReadOnlyList<SpeakerRunItemRecord> Items, int Total)> ListAsync(SpeakerRunItemFilter filter, int offset, int limit,
        CancellationToken token = default)
    {
        var (state, order) = filter.State switch
        {
            "decided" => ("""i."State" IN ('accepted', 'changed', 'rejected')""", """i."DecidedAt" DESC, i."Id" DESC"""),
            "unknown" => ("""
                          i."Kind" IN ('unknown', 'invalid')
                              AND NOT EXISTS (SELECT 1
                                              FROM jsonb_to_recordset(i."Words") w("lxxRefId" int4, "position" int4, "occurrence" int2)
                                                  JOIN "unshackled-word"."SpeakerWordTags" t
                                                      ON t."LxxRefId" = w."lxxRefId" AND t."Position" = w."position" AND t."Occurrence" = w."occurrence"
                                              WHERE t."Status" = 'confirmed')
                          """, """i."BibleBookId", i."Chapter", i."FirstVerse", i."Id" """),
            _ => (PendingWhere, """i."BibleBookId", i."Chapter", i."FirstVerse", i."Id" """),
        };
        var where = $"""
                     WHERE {state}
                         AND (@BibleBookId::int4 IS NULL OR i."BibleBookId" = @BibleBookId)
                         AND (@RunId::int4 IS NULL OR i."AgentRunId" = @RunId)
                         AND (@Confidence::text IS NULL OR i."Confidence" = @Confidence)
                     """;
        var parameters = new { filter.BibleBookId, filter.RunId, filter.Confidence, Limit = limit, Offset = offset };

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition($"""
            SELECT count(*)::int4
            FROM "unshackled-word"."SpeakerRunItems" i
            {where}
            """, parameters, cancellationToken: token));
        var rows = await connection.QueryAsync<Row>(new CommandDefinition($"""
            {Select}
            {where}
            ORDER BY {order}
            LIMIT @Limit OFFSET @Offset
            """, parameters, cancellationToken: token));

        return (rows.Select(r => r.ToRecord()).ToList(), total);
    }

    public async Task<int> CountPendingAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition($"""
            SELECT count(*)::int4
            FROM "unshackled-word"."SpeakerRunItems" i
            WHERE {PendingWhere}
            """, cancellationToken: token));
    }

    public async Task<SpeakerDecisionStatus> DecideAsync(int id, int maintainerId, SpeakerRunItemDecision decision, IReadOnlyCollection<int> stepWordIds,
        Func<SpeakerRunItemRecord, IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var status = await DecideAsync(connection, transaction, id, maintainerId, decision, stepWordIds, plan, token);

        transaction.Commit();
        return status;
    }

    public static async Task<SpeakerDecisionStatus> DecideAsync(IDbConnection connection, IDbTransaction transaction, int id, int maintainerId,
        SpeakerRunItemDecision decision, IReadOnlyCollection<int> stepWordIds,
        Func<SpeakerRunItemRecord, IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default)
    {
        if (await GetAsync(connection, transaction, id, token) is not { } found)
        {
            return SpeakerDecisionStatus.NotFound;
        }

        await SpeakerTagRepository.LockChapterAsync(connection, transaction, found.BibleBookId, found.Chapter, token);
        var item = (await GetAsync(connection, transaction, id, token, forUpdate: true))!;

        if (item.State != SpeakerRunItemStates.Pending)
        {
            return SpeakerDecisionStatus.NotPending;
        }

        if (decision.State != SpeakerRunItemStates.Rejected)
        {
            var stale = false;
            var write = new SpeakerTagWrite(item.BibleBookId <= 39, item.BibleBookId, item.Chapter, maintainerId, AcceptAction,
                decision.State == SpeakerRunItemStates.Accepted ? item.AgentRunId : null);
            await SpeakerTagRepository.ApplyAsync(connection, transaction, write, stepWordIds, words =>
            {
                var changes = plan(item, words);
                stale = changes is null;
                return changes;
            }, token);

            if (stale)
            {
                return SpeakerDecisionStatus.Stale;
            }
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM "unshackled-word"."SpeakerWordTags"
            WHERE 1=1
                AND "LxxRefId" = @LxxRefId
                AND "Position" = @Position
                AND "Occurrence" = @Occurrence
                AND "Status" = 'proposed'
            """, item.Words.Select(w => new { w.LxxRefId, w.Position, w.Occurrence }).ToList(), transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE "unshackled-word"."SpeakerRunItems"
            SET "State" = @State
              , "FinalSpeakerId" = @FinalSpeakerId
              , "DecidedByUserId" = @MaintainerId
              , "DecidedAt" = now()
            WHERE "Id" = @Id
            """, new { Id = id, decision.State, decision.FinalSpeakerId, MaintainerId = maintainerId }, transaction, cancellationToken: token));

        return SpeakerDecisionStatus.Ok;
    }

    private static async Task<SpeakerRunItemRecord?> GetAsync(IDbConnection connection, IDbTransaction? transaction, int id, CancellationToken token,
        bool forUpdate = false)
    {
        var sql = $"""
                   {Select}
                   WHERE i."Id" = @Id
                   {(forUpdate ? "FOR UPDATE OF i" : string.Empty)}
                   """;

        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));
        return row?.ToRecord();
    }

    private sealed class Row
    {
        public int Id { get; init; }
        public int? AgentRunId { get; init; }
        public string? Model { get; init; }
        public int BibleBookId { get; init; }
        public int Chapter { get; init; }
        public string Kind { get; init; } = default!;
        public int? SpeakerId { get; init; }
        public string? Name { get; init; }
        public string? Confidence { get; init; }
        public string? Reason { get; init; }
        public string Words { get; init; } = default!;
        public string BaseHash { get; init; } = default!;
        public string? State { get; init; }
        public int? FinalSpeakerId { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? DecidedAt { get; init; }
        public string? DecidedByDisplayName { get; init; }

        public SpeakerRunItemRecord ToRecord() => new(Id, AgentRunId, Model, BibleBookId, Chapter, Kind, SpeakerId, Name, Confidence, Reason,
            JsonSerializer.Deserialize<List<SpeakerProposalWord>>(Words, Json)!, BaseHash, State, FinalSpeakerId, Utc(CreatedAt),
            DecidedAt is { } decided ? Utc(decided) : null, DecidedByDisplayName);

        private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
