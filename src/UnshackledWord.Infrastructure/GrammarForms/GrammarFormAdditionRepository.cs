using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.GrammarForms;

/// <summary>Table <c>LemmaFormAdditions</c> (migration 0068): each write refreshes the group's <c>added</c> rows and appends an admin log entry in the same transaction.</summary>
public sealed partial class GrammarFormAdditionRepository : IGrammarFormAdditionRepository
{
    private readonly IDbConnectionFactory _factory;
    private readonly IAdminLogRepository _adminLog;

    public GrammarFormAdditionRepository(IDbConnectionFactory factory, IAdminLogRepository adminLog)
    {
        _factory = factory;
        _adminLog = adminLog;
    }

    public async Task<IReadOnlyList<GrammarFormAddition>> ListAsync(string? lemmaKey, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GrammarFormAdditionStore.ListAsync(connection, null, lemmaKey, token);
    }

    public async Task<GrammarFormAddition?> GetAsync(int id, CancellationToken token = default)
    {
        const string sql = $"""
                            SELECT {GrammarFormAdditionStore.SelectColumns}
                            FROM "unshackled-word"."LemmaFormAdditions" a
                            WHERE 1=1
                                AND a."Id" = @Id
                            """;

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return (await connection.QuerySingleOrDefaultAsync<GrammarFormAdditionStore.AdditionRow>(new CommandDefinition(sql, new { Id = id }, cancellationToken: token)))?.ToAddition();
    }

    public async Task<int> CountAttestedAsync(int groupId, string code, string suffix, string formKey, CancellationToken token = default)
    {
        const string sql = """
                           SELECT coalesce(sum(f."Occurrences"), 0)::int4
                           FROM "unshackled-word"."LemmaForms" f
                           WHERE 1=1
                               AND f."GroupId" = @GroupId
                               AND f."Corpus" <> 'added'
                               AND f."Status" = 'confirmed'
                               AND f."Code" = @Code
                               AND f."FormKey" = @FormKey
                               AND f."Suffix" IS NOT DISTINCT FROM NULLIF(@Suffix, '')
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, new { GroupId = groupId, Code = code, FormKey = formKey, Suffix = suffix },
            cancellationToken: token));
    }

    public async Task<GrammarFormAddition?> FindDuplicateAsync(string lemmaKey, string code, string suffix, string formKey, int? exceptId, CancellationToken token = default)
    {
        const string sql = $"""
                            SELECT {GrammarFormAdditionStore.SelectColumns}
                            FROM "unshackled-word"."LemmaFormAdditions" a
                            WHERE 1=1
                                AND a."LemmaKey" = @LemmaKey
                                AND a."Code" = @Code
                                AND a."Suffix" = @Suffix
                                AND a."FormKey" = @FormKey
                                AND (@ExceptId::int4 IS NULL OR a."Id" <> @ExceptId)
                            """;

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return (await connection.QueryFirstOrDefaultAsync<GrammarFormAdditionStore.AdditionRow>(new CommandDefinition(sql,
            new { LemmaKey = lemmaKey, Code = code, Suffix = suffix, FormKey = formKey, ExceptId = exceptId }, cancellationToken: token)))?.ToAddition();
    }

    public async Task<GrammarFormAddition> InsertAsync(string lemmaKey, GrammarFormAdditionCandidate candidate, string source, int actorUserId, string? gloss,
        CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var saved = await InsertAsync(connection, transaction, lemmaKey, candidate, source, actorUserId, token);
        await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, [lemmaKey], token);
        if (!string.IsNullOrWhiteSpace(gloss))
        {
            await SaveHumanGlossAsync(connection, transaction, lemmaKey, saved.Code, saved.Suffix, gloss.Trim(), actorUserId, token);
        }

        await _adminLog.AppendAsync(new AdminLogEntry(actorUserId, AdminLogActions.LemmaFormAdded, DetailsJson: Details(null, saved)), transaction, token);
        transaction.Commit();

        return saved;
    }

    private static Task SaveHumanGlossAsync(IDbConnection connection, IDbTransaction transaction, string lemmaKey, string code, string suffix, string gloss, int actorUserId,
        CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."LemmaFormGlosses" ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId")
                           VALUES (@LemmaKey, @Code, @Suffix, @Gloss, 'confirmed', 'human', @UserId)
                           ON CONFLICT ("LemmaKey", "Code", "Suffix") DO UPDATE
                               SET "Gloss" = EXCLUDED."Gloss"
                                 , "Status" = 'confirmed'
                                 , "Source" = 'human'
                                 , "UserId" = EXCLUDED."UserId"
                                 , "AgentRunId" = NULL
                                 , "UpdatedAt" = now()
                           """;

        return connection.ExecuteAsync(new CommandDefinition(sql, new { LemmaKey = lemmaKey, Code = code, Suffix = suffix, Gloss = gloss, UserId = actorUserId }, transaction, cancellationToken: token));
    }

    public async Task<GrammarFormAddition> UpdateAsync(GrammarFormAddition before, GrammarFormAdditionCandidate candidate, string source, int actorUserId,
        string? gloss = null, CancellationToken token = default)
    {
        const string sql = $"""
                            UPDATE "unshackled-word"."LemmaFormAdditions" a
                            SET "Strongs" = @Strongs
                              , "Code" = @Code
                              , "Suffix" = @Suffix
                              , "Form" = @Form
                              , "FormKey" = @FormKey
                              , "Source" = @Source
                              , "Status" = 'confirmed'
                              , "Origin" = 'human'
                              , "AgentRunId" = NULL
                              , "UserId" = @UserId
                              , "UpdatedAt" = now()
                            WHERE 1=1
                                AND a."Id" = @Id
                            RETURNING {GrammarFormAdditionStore.SelectColumns}
                            """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var saved = (await connection.QuerySingleAsync<GrammarFormAdditionStore.AdditionRow>(new CommandDefinition(sql, new
        {
            before.Id,
            candidate.Strongs,
            candidate.Code,
            candidate.Suffix,
            candidate.Form,
            candidate.FormKey,
            Source = source,
            UserId = actorUserId
        }, transaction, cancellationToken: token))).ToAddition();
        await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, [before.LemmaKey], token);
        if (!string.IsNullOrWhiteSpace(gloss))
        {
            await SaveHumanGlossAsync(connection, transaction, saved.LemmaKey, saved.Code, saved.Suffix, gloss.Trim(), actorUserId, token);
        }

        await _adminLog.AppendAsync(new AdminLogEntry(actorUserId, AdminLogActions.LemmaFormUpdated, DetailsJson: Details(before, saved)), transaction, token);
        transaction.Commit();

        return saved;
    }

    public async Task<GrammarFormAddition> SetStatusAsync(GrammarFormAddition before, string status, int actorUserId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var saved = await SetStatusAsync(connection, transaction, before.Id, status, actorUserId, token);
        await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, [before.LemmaKey], token);
        await _adminLog.AppendAsync(new AdminLogEntry(actorUserId, AdminLogActions.LemmaFormUpdated, DetailsJson: Details(before, saved)), transaction, token);
        transaction.Commit();

        return saved;
    }

    /// <summary>Sets the status of one addition on a given connection and transaction (public for a database test that rolls back); does not refresh <c>LemmaForms</c>.</summary>
    public static async Task<GrammarFormAddition> SetStatusAsync(IDbConnection connection, IDbTransaction transaction, int id, string status, int? userId,
        CancellationToken token = default)
    {
        const string sql = $"""
                            UPDATE "unshackled-word"."LemmaFormAdditions" a
                            SET "Status" = @Status
                              , "UserId" = @UserId
                              , "UpdatedAt" = now()
                            WHERE 1=1
                                AND a."Id" = @Id
                            RETURNING {GrammarFormAdditionStore.SelectColumns}
                            """;

        return (await connection.QuerySingleAsync<GrammarFormAdditionStore.AdditionRow>(new CommandDefinition(sql, new { Id = id, Status = status, UserId = userId },
            transaction, cancellationToken: token))).ToAddition();
    }

    public async Task DeleteAsync(GrammarFormAddition before, int actorUserId, CancellationToken token = default)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."LemmaFormAdditions" a
                           WHERE 1=1
                               AND a."Id" = @Id
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync(new CommandDefinition(sql, new { before.Id }, transaction, cancellationToken: token));
        await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, [before.LemmaKey], token);
        await _adminLog.AppendAsync(new AdminLogEntry(actorUserId, AdminLogActions.LemmaFormRemoved, DetailsJson: Details(before, null)), transaction, token);
        transaction.Commit();
    }

    public Task<IReadOnlyList<AttestedAddition>> GetAttestedAsync(CancellationToken token = default) => GrammarFormAdditionStore.GetAttestedAsync(_factory, token);

    /// <summary>
    /// Inserts one addition on a given connection and transaction (public for a database test that rolls back); confirmed/human unless a form-fill run writes a
    /// proposal (<paramref name="status"/> proposed, <paramref name="origin"/> ai, <paramref name="agentRunId"/>). Does not refresh <c>LemmaForms</c>.
    /// </summary>
    public static async Task<GrammarFormAddition> InsertAsync(IDbConnection connection, IDbTransaction transaction, string lemmaKey, GrammarFormAdditionCandidate candidate,
        string source, int? userId, CancellationToken token = default, string status = GrammarFormAdditionStatus.Confirmed,
        string origin = GrammarFormAdditionOrigin.Human, int? agentRunId = null)
    {
        const string sql = $"""
                            INSERT INTO "unshackled-word"."LemmaFormAdditions" AS a ("LemmaKey", "Strongs", "Code", "Suffix", "Form", "FormKey", "Source", "UserId",
                                                                                     "Status", "Origin", "AgentRunId")
                            VALUES (@LemmaKey, @Strongs, @Code, @Suffix, @Form, @FormKey, @Source, @UserId, @Status, @Origin, @AgentRunId)
                            RETURNING {GrammarFormAdditionStore.SelectColumns}
                            """;

        return (await connection.QuerySingleAsync<GrammarFormAdditionStore.AdditionRow>(new CommandDefinition(sql, new
        {
            LemmaKey = lemmaKey,
            candidate.Strongs,
            candidate.Code,
            candidate.Suffix,
            candidate.Form,
            candidate.FormKey,
            Source = source,
            UserId = userId,
            Status = status,
            Origin = origin,
            AgentRunId = agentRunId
        }, transaction, cancellationToken: token))).ToAddition();
    }

    private static string Details(GrammarFormAddition? before, GrammarFormAddition? after) =>
        JsonSerializer.Serialize(new { entity = "lemma-form-addition", lemmaKey = (after ?? before)!.LemmaKey, before = Describe(before), after = Describe(after) });

    private static object? Describe(GrammarFormAddition? a) =>
        a is null ? null : new { a.Id, a.Strongs, a.Code, a.Suffix, a.Form, a.Source, a.Status, a.Origin };
}
