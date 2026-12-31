using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Infrastructure.Speakers;

/// <summary>
/// Dapper access to <c>SpeakerTagProposals</c> (roadmap 0041.7, migration 0084). Accepting writes through
/// <see cref="SpeakerTagRepository.ApplyAsync(IDbConnection, IDbTransaction, SpeakerTagWrite, IReadOnlyCollection{int}, Func{IReadOnlyList{SpeakerStepValueRow}, IReadOnlyList{SpeakerTagChange}?}, CancellationToken)"/>
/// in the same transaction. The chapter lock is always taken before a row lock. The static methods run on a given transaction so the database tests can
/// roll back.
/// </summary>
public sealed class SpeakerProposalRepository : ISpeakerProposalRepository
{
    public const string AcceptAction = "proposal_accepted";

    private const string Select = """
                                  SELECT p."Id"
                                       , p."BibleBookId"
                                       , p."Chapter"
                                       , p."FirstLxxRefId"
                                       , p."FirstPosition"
                                       , p."FirstOccurrence"
                                       , p."LastLxxRefId"
                                       , p."LastPosition"
                                       , p."LastOccurrence"
                                       , p."Reset"
                                       , p."SpeakerId"
                                       , p."BaseHash"
                                       , p."Words"::text "Words"
                                       , p."UserId"
                                       , p."CreatedAt"
                                       , p."State"
                                       , p."DecidedAt"
                                       , p."Reason"
                                       , u."DisplayName" "AuthorDisplayName"
                                       , d."DisplayName" "DecidedByDisplayName"
                                  FROM "unshackled-word"."SpeakerTagProposals" p
                                      JOIN "unshackled-word"."Users" u ON u."Id" = p."UserId"
                                      LEFT JOIN "unshackled-word"."Users" d ON d."Id" = p."DecidedByUserId"
                                  """;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IDbConnectionFactory _factory;

    public SpeakerProposalRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<SpeakerProposalRecord?> GetAsync(int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await GetAsync(connection, null, id, token);
    }

    public async Task<SpeakerProposalRecord?> ProposeAsync(SpeakerProposalTarget target, IReadOnlyCollection<int> stepWordIds,
        Func<IReadOnlyList<SpeakerStepValueRow>, SpeakerProposalPlan> plan, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await ProposeAsync(connection, transaction, target, stepWordIds, plan, token);

        transaction.Commit();
        return result;
    }

    public async Task<SpeakerProposalDecision> AcceptAsync(int id, int maintainerId, IReadOnlyCollection<int> stepWordIds,
        Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await AcceptAsync(connection, transaction, id, maintainerId, stepWordIds, plan, token);

        transaction.Commit();
        return result;
    }

    public async Task<SpeakerProposalDecision> RejectAsync(int id, int maintainerId, string reason, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await RejectAsync(connection, transaction, id, maintainerId, reason, token);

        transaction.Commit();
        return result;
    }

    public async Task<IReadOnlyList<SpeakerProposalRecord>> GetOfUserAsync(int userId, int? bibleBookId, int? chapter, int limit, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await GetOfUserAsync(connection, null, userId, bibleBookId, chapter, limit, token);
    }

    public async Task<(IReadOnlyList<SpeakerProposalRecord> Items, int Total, int Pending)> ListAsync(int offset, int limit, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await ListAsync(connection, null, offset, limit, token);
    }

    public static async Task<SpeakerProposalRecord?> GetAsync(IDbConnection connection, IDbTransaction? transaction, int id, CancellationToken token = default,
        bool forUpdate = false)
    {
        var sql = $"""
                   {Select}
                   WHERE 1=1
                       AND p."Id" = @Id
                   {(forUpdate ? "FOR UPDATE OF p" : string.Empty)}
                   """;

        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));
        return row?.ToRecord();
    }

    public static async Task<SpeakerProposalRecord?> ProposeAsync(IDbConnection connection, IDbTransaction transaction, SpeakerProposalTarget target,
        IReadOnlyCollection<int> stepWordIds, Func<IReadOnlyList<SpeakerStepValueRow>, SpeakerProposalPlan> plan, CancellationToken token = default)
    {
        const string supersede = """
                                 UPDATE "unshackled-word"."SpeakerTagProposals" p
                                 SET "State" = 'superseded'
                                   , "DecidedAt" = now()
                                 WHERE 1=1
                                     AND p."UserId" = @UserId
                                     AND p."State" = 'pending'
                                     AND p."BibleBookId" = @BibleBookId
                                     AND p."FirstLxxRefId" = @FirstLxxRefId
                                     AND p."FirstPosition" = @FirstPosition
                                     AND p."FirstOccurrence" = @FirstOccurrence
                                     AND p."LastLxxRefId" = @LastLxxRefId
                                     AND p."LastPosition" = @LastPosition
                                     AND p."LastOccurrence" = @LastOccurrence
                                 RETURNING p."Id"
                                 """;
        const string insert = """
                              INSERT INTO "unshackled-word"."SpeakerTagProposals"
                                  ("BibleBookId", "Chapter", "FirstLxxRefId", "FirstPosition", "FirstOccurrence", "LastLxxRefId", "LastPosition", "LastOccurrence", "Reset", "SpeakerId", "BaseHash", "Words", "UserId")
                              VALUES (@BibleBookId, @Chapter, @FirstLxxRefId, @FirstPosition, @FirstOccurrence, @LastLxxRefId, @LastPosition, @LastOccurrence, @Reset, @SpeakerId, @BaseHash, @Words::jsonb, @UserId)
                              RETURNING "Id"
                              """;

        await SpeakerTagRepository.LockChapterAsync(connection, transaction, target.BibleBookId, target.Chapter, token);
        var decided = plan(await SpeakerTagRepository.ReadValuesAsync(connection, transaction, target.BibleBookId <= 39, stepWordIds, token));
        if (decided.Stale)
        {
            return null;
        }

        var parameters = new DynamicParameters(new
        {
            target.UserId, target.BibleBookId, target.Chapter,
            FirstLxxRefId = target.First.LxxRefId, FirstPosition = target.First.Position, FirstOccurrence = target.First.Occurrence,
            LastLxxRefId = target.Last.LxxRefId, LastPosition = target.Last.Position, LastOccurrence = target.Last.Occurrence,
        });
        var superseded = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(supersede, parameters, transaction, cancellationToken: token));
        if (decided.Draft is not { } draft)
        {
            return superseded is { } old ? await GetAsync(connection, transaction, old, token) : null;
        }

        parameters.AddDynamicParams(new { draft.Reset, draft.SpeakerId, draft.BaseHash, Words = JsonSerializer.Serialize(draft.Words, Json) });
        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(insert, parameters, transaction, cancellationToken: token));
        return await GetAsync(connection, transaction, id, token);
    }

    public static async Task<SpeakerProposalDecision> AcceptAsync(IDbConnection connection, IDbTransaction transaction, int id, int maintainerId,
        IReadOnlyCollection<int> stepWordIds, Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default)
    {
        var proposal = await GetAsync(connection, transaction, id, token);
        if (proposal is null)
        {
            return new SpeakerProposalDecision(SpeakerDecisionStatus.NotFound);
        }

        await SpeakerTagRepository.LockChapterAsync(connection, transaction, proposal.BibleBookId, proposal.Chapter, token);
        proposal = (await GetAsync(connection, transaction, id, token, forUpdate: true))!;
        if (proposal.State != SpeakerProposalStates.Pending)
        {
            return new SpeakerProposalDecision(SpeakerDecisionStatus.NotPending, proposal);
        }

        var stale = false;
        var write = new SpeakerTagWrite(proposal.BibleBookId <= 39, proposal.BibleBookId, proposal.Chapter, maintainerId, AcceptAction);
        await SpeakerTagRepository.ApplyAsync(connection, transaction, write, stepWordIds, words =>
        {
            var changes = plan(words);
            stale = changes is null;
            return changes;
        }, token);

        return stale
            ? new SpeakerProposalDecision(SpeakerDecisionStatus.Stale, proposal)
            : new SpeakerProposalDecision(SpeakerDecisionStatus.Ok,
                await DecideAsync(connection, transaction, id, SpeakerProposalStates.Accepted, maintainerId, null, token));
    }

    public static async Task<SpeakerProposalDecision> RejectAsync(IDbConnection connection, IDbTransaction transaction, int id, int maintainerId, string reason,
        CancellationToken token = default)
    {
        var proposal = await GetAsync(connection, transaction, id, token, forUpdate: true);
        if (proposal is null)
        {
            return new SpeakerProposalDecision(SpeakerDecisionStatus.NotFound);
        }

        return proposal.State != SpeakerProposalStates.Pending
            ? new SpeakerProposalDecision(SpeakerDecisionStatus.NotPending, proposal)
            : new SpeakerProposalDecision(SpeakerDecisionStatus.Ok,
                await DecideAsync(connection, transaction, id, SpeakerProposalStates.Rejected, maintainerId, reason, token));
    }

    public static async Task<IReadOnlyList<SpeakerProposalRecord>> GetOfUserAsync(IDbConnection connection, IDbTransaction? transaction, int userId,
        int? bibleBookId, int? chapter, int limit, CancellationToken token = default)
    {
        const string sql = $"""
                            {Select}
                            WHERE 1=1
                                AND p."UserId" = @UserId
                                AND (@BibleBookId::int4 IS NULL OR p."BibleBookId" = @BibleBookId)
                                AND (@Chapter::int4 IS NULL OR p."Chapter" = @Chapter)
                            ORDER BY p."CreatedAt" DESC, p."Id" DESC
                            LIMIT @Limit
                            """;

        var rows = await connection.QueryAsync<Row>(new CommandDefinition(sql,
            new { UserId = userId, BibleBookId = bibleBookId, Chapter = chapter, Limit = limit }, transaction, cancellationToken: token));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    /// <summary>Open suggestions (alias <c>p</c>), as counted on "Sprecher prüfen" and on the dashboard (roadmap 0046.3).</summary>
    internal const string PendingWhere = """p."State" = 'pending'""";

    public static async Task<(IReadOnlyList<SpeakerProposalRecord> Items, int Total, int Pending)> ListAsync(IDbConnection connection, IDbTransaction? transaction,
        int offset, int limit, CancellationToken token = default)
    {
        const string counts = $"""
                              SELECT count(*)::int4 "Total"
                                   , (count(*) FILTER (WHERE {PendingWhere}))::int4 "Pending"
                              FROM "unshackled-word"."SpeakerTagProposals" p
                              WHERE p."State" <> 'superseded'
                              """;
        const string sql = $"""
                            {Select}
                            WHERE p."State" <> 'superseded'
                            ORDER BY (p."State" <> 'pending')
                                   , p."DecidedAt" DESC NULLS FIRST
                                   , p."BibleBookId"
                                   , p."Chapter"
                                   , p."FirstLxxRefId"
                                   , p."FirstPosition"
                                   , p."CreatedAt"
                                   , p."Id"
                            LIMIT @Limit OFFSET @Offset
                            """;

        var (total, pending) = await connection.QuerySingleAsync<(int, int)>(new CommandDefinition(counts, null, transaction, cancellationToken: token));
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(sql, new { Limit = limit, Offset = offset }, transaction, cancellationToken: token));
        return (rows.Select(r => r.ToRecord()).ToList(), total, pending);
    }

    private static async Task<SpeakerProposalRecord> DecideAsync(IDbConnection connection, IDbTransaction transaction, int id, string state, int maintainerId,
        string? reason, CancellationToken token)
    {
        const string sql = """
                           UPDATE "unshackled-word"."SpeakerTagProposals" p
                           SET "State" = @State
                             , "DecidedByUserId" = @MaintainerId
                             , "DecidedAt" = now()
                             , "Reason" = @Reason
                           WHERE p."Id" = @Id
                           """;

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id, State = state, MaintainerId = maintainerId, Reason = reason }, transaction,
            cancellationToken: token));
        return (await GetAsync(connection, transaction, id, token))!;
    }

    private sealed class Row
    {
        public int Id { get; init; }
        public int BibleBookId { get; init; }
        public int Chapter { get; init; }
        public int FirstLxxRefId { get; init; }
        public int FirstPosition { get; init; }
        public short FirstOccurrence { get; init; }
        public int LastLxxRefId { get; init; }
        public int LastPosition { get; init; }
        public short LastOccurrence { get; init; }
        public bool Reset { get; init; }
        public int? SpeakerId { get; init; }
        public string BaseHash { get; init; } = default!;
        public string Words { get; init; } = default!;
        public int UserId { get; init; }
        public DateTime CreatedAt { get; init; }
        public string State { get; init; } = default!;
        public DateTime? DecidedAt { get; init; }
        public string? Reason { get; init; }
        public string AuthorDisplayName { get; init; } = string.Empty;
        public string? DecidedByDisplayName { get; init; }

        public SpeakerProposalRecord ToRecord() => new(Id, BibleBookId, Chapter, new SpeakerWordRef(FirstLxxRefId, FirstPosition, FirstOccurrence),
            new SpeakerWordRef(LastLxxRefId, LastPosition, LastOccurrence), Reset, SpeakerId, BaseHash,
            JsonSerializer.Deserialize<List<SpeakerProposalWord>>(Words, Json)!, UserId, Utc(CreatedAt), State,
            DecidedAt is { } decided ? Utc(decided) : null, Reason, AuthorDisplayName, DecidedByDisplayName);

        private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
