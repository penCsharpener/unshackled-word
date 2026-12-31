using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Infrastructure.PrintLayouts;

/// <summary>
/// Suggestions and their review (roadmap 0040.12): <c>PrintLayoutProposals</c> and the decision on proposed editions. Lock order: the advisory
/// lock of the user, then the edition row, then the proposal row.
/// </summary>
public sealed partial class PrintLayoutRepository
{
    /// <summary>Class of the advisory lock that makes the per-user limits hold.</summary>
    private const int UserLockClass = 40;

    private const string SelectProposal = """
                                          SELECT p."Id"
                                               , p."PrintLayoutId"
                                               , p."Page"
                                               , p."Desired"::text AS "Desired"
                                               , p."BaseUpdatedAt"
                                               , p."UserId"
                                               , p."CreatedAt"
                                               , p."State"
                                               , p."DecidedAt"
                                               , p."Reason"
                                               , l."Name" AS "PrintLayoutName"
                                               , l."State" AS "PrintLayoutState"
                                               , u."DisplayName" AS "AuthorDisplayName"
                                          FROM "unshackled-word"."PrintLayoutProposals" p
                                          INNER JOIN "unshackled-word"."PrintLayouts" l ON l."Id" = p."PrintLayoutId"
                                          INNER JOIN "unshackled-word"."Users" u ON u."Id" = p."UserId"
                                          """;

    public Task<PrintProposalWrite> ProposePageAsync(int id, int page, int userId, PrintPageContent content,
        Func<PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token = default) =>
        InTransactionAsync((c, t) => ProposePageAsync(c, t, id, page, userId, content, plan, token), token);

    public async Task<PrintPageProposal?> GetPendingProposalAsync(int id, int page, int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetPendingProposalAsync(connection, null, id, page, userId, token);
    }

    public async Task<IReadOnlyList<PrintPageProposal>> GetProposalsOfUserAsync(int userId, int limit, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetProposalsOfUserAsync(connection, null, userId, limit, token);
    }

    public async Task<(IReadOnlyList<PrintPageProposal> Items, int Total)> GetPendingProposalsAsync(int page, int pageSize,
        CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetPendingProposalsAsync(connection, null, page, pageSize, token);
    }

    public async Task<IReadOnlyList<PrintEditionProposal>> GetProposedLayoutsAsync(int limit, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetProposedLayoutsAsync(connection, null, limit, token);
    }

    public Task<PrintProposalDecision> AcceptProposalAsync(int proposalId, int maintainerId,
        Func<PrintPageProposal, PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token = default) =>
        InTransactionAsync((c, t) => AcceptProposalAsync(c, t, _adminLog, proposalId, maintainerId, plan, token), token);

    public Task<PrintProposalDecision> RejectProposalAsync(int proposalId, int maintainerId, string? reason, CancellationToken token = default) =>
        InTransactionAsync((c, t) => RejectProposalAsync(c, t, _adminLog, proposalId, maintainerId, reason, token), token);

    public Task<PrintEditionDecision> AcceptLayoutAsync(int id, int maintainerId, CancellationToken token = default) =>
        InTransactionAsync((c, t) => DecideLayoutAsync(c, t, _adminLog, id, maintainerId, PrintLayoutStates.Active, null, token), token);

    public Task<PrintEditionDecision> RejectLayoutAsync(int id, int maintainerId, string? reason, CancellationToken token = default) =>
        InTransactionAsync((c, t) => DecideLayoutAsync(c, t, _adminLog, id, maintainerId, PrintLayoutStates.Rejected, reason, token), token);

    private async Task<T> InTransactionAsync<T>(Func<IDbConnection, IDbTransaction, Task<T>> work, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await work(connection, transaction);
        transaction.Commit();

        return result;
    }

    public static async Task<PrintProposalWrite> ProposePageAsync(IDbConnection connection, IDbTransaction transaction, int id, int page, int userId,
        PrintPageContent content, Func<PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token = default)
    {
        const string count = """
                             SELECT count(*)::int4
                             FROM "unshackled-word"."PrintLayoutProposals" p
                             WHERE 1=1
                                 AND p."UserId" = @UserId
                                 AND p."State" = 'pending'
                                 AND NOT (p."PrintLayoutId" = @Id AND p."Page" = @Page)
                             """;

        const string supersede = """
                                 UPDATE "unshackled-word"."PrintLayoutProposals" p
                                 SET "State" = 'superseded'
                                   , "DecidedAt" = now()
                                 WHERE 1=1
                                     AND p."UserId" = @UserId
                                     AND p."PrintLayoutId" = @Id
                                     AND p."Page" = @Page
                                     AND p."State" = 'pending'
                                 """;

        const string insert = """
                              INSERT INTO "unshackled-word"."PrintLayoutProposals" ("PrintLayoutId", "Page", "Desired", "BaseUpdatedAt", "UserId")
                              VALUES (@Id, @Page, CAST(@Desired AS jsonb), @BaseUpdatedAt, @UserId)
                              """;

        await LockUserAsync(connection, transaction, userId, token);
        var layout = await GetAsync(connection, transaction, id, token, forUpdate: true);
        if (layout is null) return new PrintProposalWrite(Missing("The edition does not exist."));

        var recorded = new PrintRecorded(
            await GetColumnsAsync(connection, transaction, id, token),
            await GetBreaksAsync(connection, transaction, id, token),
            await GetPagesAsync(connection, transaction, id, token));

        var planned = plan(layout, recorded);
        if (planned.Status != PrintLayoutStatus.Ok) return new PrintProposalWrite(planned);

        var parameters = new { Id = id, Page = page, UserId = userId };
        var changes = JsonSerializer.Serialize(planned.Before, Json) != JsonSerializer.Serialize(planned.After, Json);
        if (changes && await connection.ExecuteScalarAsync<int>(new CommandDefinition(count, parameters, transaction, cancellationToken: token))
            >= PrintLayoutRules.MaxPendingProposals)
        {
            return new PrintProposalWrite(Refused(PrintLayoutErrorCodes.TooManyProposals,
                $"You already have {PrintLayoutRules.MaxPendingProposals} pending suggestions. Wait for a maintainer to decide them."));
        }

        await connection.ExecuteAsync(new CommandDefinition(supersede, parameters, transaction, cancellationToken: token));
        if (!changes) return new PrintProposalWrite();

        var next = planned.Before!.NextPage is { } n ? new PrintWordRequest { HebRefId = n.HebRefId, Position = n.Position } : null;
        var desired = JsonSerializer.Serialize(new PrintProposedPage(content, next), Json);
        var baseUpdatedAt = recorded.Pages.FirstOrDefault(p => p.Page == page)?.UpdatedAt;
        await connection.ExecuteAsync(new CommandDefinition(insert,
            new { Id = id, Page = page, Desired = desired, BaseUpdatedAt = baseUpdatedAt, UserId = userId }, transaction, cancellationToken: token));

        return new PrintProposalWrite(Proposal: await GetPendingProposalAsync(connection, transaction, id, page, userId, token));
    }

    public static async Task<PrintPageProposal?> GetPendingProposalAsync(IDbConnection connection, IDbTransaction? transaction, int id, int page,
        int userId, CancellationToken token = default)
    {
        const string sql = $"""
                            {SelectProposal}
                            WHERE 1=1
                                AND p."UserId" = @UserId
                                AND p."PrintLayoutId" = @Id
                                AND p."Page" = @Page
                                AND p."State" = 'pending'
                            """;

        var row = await connection.QuerySingleOrDefaultAsync<ProposalRow>(new CommandDefinition(sql, new { Id = id, Page = page, UserId = userId },
            transaction, cancellationToken: token));

        return row?.ToProposal();
    }

    public static async Task<IReadOnlyList<PrintPageProposal>> GetProposalsOfUserAsync(IDbConnection connection, IDbTransaction? transaction,
        int userId, int limit, CancellationToken token = default)
    {
        const string sql = $"""
                            {SelectProposal}
                            WHERE 1=1
                                AND p."UserId" = @UserId
                            ORDER BY p."CreatedAt" DESC, p."Id" DESC
                            LIMIT @Limit
                            """;

        var rows = await connection.QueryAsync<ProposalRow>(new CommandDefinition(sql, new { UserId = userId, Limit = limit }, transaction,
            cancellationToken: token));

        return rows.Select(r => r.ToProposal()).ToList();
    }

    /// <summary>Open suggestions (alias <c>p</c>), as listed for review and counted for the dashboard (roadmap 0046.3).</summary>
    internal const string PendingWhere = """p."State" = 'pending'""";

    public static async Task<(IReadOnlyList<PrintPageProposal> Items, int Total)> GetPendingProposalsAsync(IDbConnection connection,
        IDbTransaction? transaction, int page, int pageSize, CancellationToken token = default)
    {
        const string count = $"""
                             SELECT count(*)::int4
                             FROM "unshackled-word"."PrintLayoutProposals" p
                             WHERE 1=1
                                 AND {PendingWhere}
                             """;

        const string sql = $"""
                            {SelectProposal}
                            WHERE 1=1
                                AND {PendingWhere}
                            ORDER BY l."Name", p."PrintLayoutId", p."Page", p."CreatedAt", p."Id"
                            LIMIT @PageSize OFFSET @Offset
                            """;

        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(count, transaction: transaction, cancellationToken: token));
        var rows = await connection.QueryAsync<ProposalRow>(new CommandDefinition(sql,
            new { PageSize = pageSize, Offset = (long)(page - 1) * pageSize }, transaction, cancellationToken: token));

        return (rows.Select(r => r.ToProposal()).ToList(), total);
    }

    public static async Task<IReadOnlyList<PrintEditionProposal>> GetProposedLayoutsAsync(IDbConnection connection, IDbTransaction? transaction,
        int limit, CancellationToken token = default)
    {
        const string sql = """
                           SELECT l."Id"
                                , u."DisplayName"
                           FROM "unshackled-word"."PrintLayouts" l
                           LEFT JOIN "unshackled-word"."Users" u ON u."Id" = l."CreatedByUserId"
                           WHERE 1=1
                               AND l."State" = 'proposed'
                           ORDER BY l."Id"
                           LIMIT @Limit
                           """;

        var rows = await connection.QueryAsync<(int Id, string? DisplayName)>(new CommandDefinition(sql, new { Limit = limit }, transaction,
            cancellationToken: token));
        var result = new List<PrintEditionProposal>();
        foreach (var row in rows)
        {
            if (await GetAsync(connection, transaction, row.Id, token) is { } layout) result.Add(new PrintEditionProposal(layout, row.DisplayName));
        }

        return result;
    }

    public static async Task<PrintProposalDecision> AcceptProposalAsync(IDbConnection connection, IDbTransaction transaction,
        IAdminLogRepository adminLog, int proposalId, int maintainerId,
        Func<PrintPageProposal, PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token = default)
    {
        const string layoutOf = """
                                SELECT p."PrintLayoutId"
                                FROM "unshackled-word"."PrintLayoutProposals" p
                                WHERE 1=1
                                    AND p."Id" = @Id
                                """;

        var layoutId = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(layoutOf, new { Id = proposalId }, transaction,
            cancellationToken: token));
        if (layoutId is not { } id || await GetAsync(connection, transaction, id, token, forUpdate: true) is not { } layout)
        {
            return new PrintProposalDecision(Missing("No such suggestion."));
        }

        var proposal = await LockProposalAsync(connection, transaction, proposalId, token);
        if (proposal is null) return new PrintProposalDecision(Missing("No such suggestion."));
        if (proposal.State != PrintProposalStates.Pending) return new PrintProposalDecision(NotPending(proposal.State), proposal);
        if (layout.Data.State == PrintLayoutStates.Proposed)
        {
            return new PrintProposalDecision(Refused(PrintLayoutErrorCodes.LayoutNotAccepted, "Accept the edition first."), proposal);
        }

        if (layout.Data.State == PrintLayoutStates.Rejected)
        {
            return new PrintProposalDecision(Refused(PrintLayoutErrorCodes.LayoutRejected, "The edition was rejected."), proposal);
        }

        var write = await ApplyPageAsync(connection, transaction, id, proposal.Page, (l, recorded) => plan(proposal, l, recorded), maintainerId,
            PrintLayoutAuditSources.Proposal, token);
        if (write.Refusal is { } refused) return new PrintProposalDecision(refused, proposal);

        var decided = await DecideProposalAsync(connection, transaction, proposalId, PrintProposalStates.Accepted, maintainerId, null, token);
        await LogProposalAsync(adminLog, transaction, maintainerId, AdminLogActions.PrintLayoutProposalAccepted, decided, token);

        return new PrintProposalDecision(Proposal: decided, Changed: write.Changed);
    }

    public static async Task<PrintProposalDecision> RejectProposalAsync(IDbConnection connection, IDbTransaction transaction,
        IAdminLogRepository adminLog, int proposalId, int maintainerId, string? reason, CancellationToken token = default)
    {
        var proposal = await LockProposalAsync(connection, transaction, proposalId, token);
        if (proposal is null) return new PrintProposalDecision(Missing("No such suggestion."));
        if (proposal.State != PrintProposalStates.Pending) return new PrintProposalDecision(NotPending(proposal.State), proposal);

        var decided = await DecideProposalAsync(connection, transaction, proposalId, PrintProposalStates.Rejected, maintainerId, reason, token);
        await LogProposalAsync(adminLog, transaction, maintainerId, AdminLogActions.PrintLayoutProposalRejected, decided, token);

        return new PrintProposalDecision(Proposal: decided);
    }

    /// <summary><paramref name="state"/> is <c>active</c> (accept) or <c>rejected</c>.</summary>
    public static async Task<PrintEditionDecision> DecideLayoutAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, int maintainerId, string state, string? reason, CancellationToken token = default)
    {
        const string decide = """
                              UPDATE "unshackled-word"."PrintLayouts" l
                              SET "State" = @State
                                , "RejectReason" = @Reason
                                , "UpdatedAt" = clock_timestamp()
                              WHERE 1=1
                                  AND l."Id" = @Id
                              """;

        const string releaseIsbns = """
                                    UPDATE "unshackled-word"."PrintLayoutIsbns" i
                                    SET "Rejected" = true
                                    WHERE 1=1
                                        AND i."PrintLayoutId" = @Id
                                    """;

        const string rejectPages = """
                                   UPDATE "unshackled-word"."PrintLayoutProposals" p
                                   SET "State" = 'rejected'
                                     , "DecidedByUserId" = @MaintainerId
                                     , "DecidedAt" = now()
                                     , "Reason" = @Reason
                                   WHERE 1=1
                                       AND p."PrintLayoutId" = @Id
                                       AND p."State" = 'pending'
                                   """;

        var before = await GetAsync(connection, transaction, id, token, forUpdate: true);
        if (before is null)
        {
            return new PrintEditionDecision(new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotFound, Message = "The edition does not exist." },
                PrintLayoutStatus.NotFound);
        }

        if (before.Data.State != PrintLayoutStates.Proposed)
        {
            return new PrintEditionDecision(new PrintLayoutProblem
            {
                Code = PrintLayoutErrorCodes.NotPending,
                Message = $"The edition is not proposed (state {before.Data.State}).",
            }, PrintLayoutStatus.Conflict);
        }

        var parameters = new { Id = id, State = state, Reason = reason, MaintainerId = maintainerId };
        await connection.ExecuteAsync(new CommandDefinition(decide, parameters, transaction, cancellationToken: token));
        var rejected = state == PrintLayoutStates.Rejected;
        if (rejected)
        {
            await connection.ExecuteAsync(new CommandDefinition(releaseIsbns, parameters, transaction, cancellationToken: token));
            await connection.ExecuteAsync(new CommandDefinition(rejectPages, parameters, transaction, cancellationToken: token));
        }

        var author = before.CreatedByUserId;
        var details = JsonSerializer.Serialize(new { printLayoutId = id, reason }, Json);
        await adminLog.AppendAsync(new AdminLogEntry(maintainerId, rejected ? AdminLogActions.PrintLayoutRejected : AdminLogActions.PrintLayoutAccepted,
            author == maintainerId ? null : author, DetailsJson: details), transaction, token);

        return new PrintEditionDecision(Layout: await GetAsync(connection, transaction, id, token));
    }

    private static Task<int> LockUserAsync(IDbConnection connection, IDbTransaction transaction, int userId, CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(@LockClass, @UserId)",
            new { LockClass = UserLockClass, UserId = userId }, transaction, cancellationToken: token));

    private static async Task<int> CountProposedAsync(IDbConnection connection, IDbTransaction transaction, int userId, CancellationToken token)
    {
        const string sql = """
                           SELECT count(*)::int4
                           FROM "unshackled-word"."PrintLayouts" l
                           WHERE 1=1
                               AND l."CreatedByUserId" = @UserId
                               AND l."State" = 'proposed'
                           """;

        await LockUserAsync(connection, transaction, userId, token);

        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, new { UserId = userId }, transaction, cancellationToken: token));
    }

    private static async Task<PrintPageProposal?> LockProposalAsync(IDbConnection connection, IDbTransaction transaction, int id, CancellationToken token)
    {
        const string sql = $"""
                            {SelectProposal}
                            WHERE 1=1
                                AND p."Id" = @Id
                            FOR UPDATE OF p
                            """;

        var row = await connection.QuerySingleOrDefaultAsync<ProposalRow>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return row?.ToProposal();
    }

    private static async Task<PrintPageProposal> DecideProposalAsync(IDbConnection connection, IDbTransaction transaction, int id, string state,
        int maintainerId, string? reason, CancellationToken token)
    {
        const string sql = """
                           UPDATE "unshackled-word"."PrintLayoutProposals" p
                           SET "State" = @State
                             , "DecidedByUserId" = @MaintainerId
                             , "DecidedAt" = now()
                             , "Reason" = @Reason
                           WHERE 1=1
                               AND p."Id" = @Id
                           """;

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id, State = state, MaintainerId = maintainerId, Reason = reason },
            transaction, cancellationToken: token));

        return (await LockProposalAsync(connection, transaction, id, token))!;
    }

    private static Task LogProposalAsync(IAdminLogRepository adminLog, IDbTransaction transaction, int maintainerId, string action,
        PrintPageProposal proposal, CancellationToken token)
    {
        var details = JsonSerializer.Serialize(new { proposalId = proposal.Id, printLayoutId = proposal.PrintLayoutId, page = proposal.Page }, Json);
        var target = proposal.UserId == maintainerId ? (int?)null : proposal.UserId;

        return adminLog.AppendAsync(new AdminLogEntry(maintainerId, action, target, DetailsJson: details), transaction, token);
    }

    private static PrintPagePlan Missing(string message) =>
        new(PrintLayoutStatus.NotFound, new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotFound, Message = message });

    private static PrintPagePlan Refused(string code, string message) =>
        new(PrintLayoutStatus.Conflict, new PrintLayoutProblem { Code = code, Message = message });

    private static PrintPagePlan NotPending(string state) =>
        Refused(PrintLayoutErrorCodes.NotPending, $"The suggestion is not pending (state {state}).");

    private sealed class ProposalRow
    {
        public int Id { get; init; }
        public int PrintLayoutId { get; init; }
        public int Page { get; init; }
        public string Desired { get; init; } = default!;
        public DateTime? BaseUpdatedAt { get; init; }
        public int UserId { get; init; }
        public DateTime CreatedAt { get; init; }
        public string State { get; init; } = default!;
        public DateTime? DecidedAt { get; init; }
        public string? Reason { get; init; }
        public string PrintLayoutName { get; init; } = default!;
        public string PrintLayoutState { get; init; } = default!;
        public string AuthorDisplayName { get; init; } = string.Empty;

        public PrintPageProposal ToProposal() => new(
            Id,
            PrintLayoutId,
            Page,
            JsonSerializer.Deserialize<PrintProposedPage>(Desired, Json)!,
            BaseUpdatedAt is { } b ? Utc(b) : null,
            UserId,
            Utc(CreatedAt),
            State,
            DecidedAt is { } d ? Utc(d) : null,
            Reason,
            PrintLayoutName,
            PrintLayoutState,
            AuthorDisplayName);

        private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
