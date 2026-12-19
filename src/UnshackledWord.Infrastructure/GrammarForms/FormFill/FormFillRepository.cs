using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.FormFill;
using UnshackledWord.Application.Features.GrammarForms.Layout;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.GrammarForms.FormFill;

/// <summary>
/// Dapper access of the <c>form-fill</c> runs (roadmap 0037.11): the selection of lemma groups with empty slots (<see cref="FormFillSlots"/> over the paradigm layout),
/// the proposal writes (<c>LemmaFormAdditions</c>, status proposed, origin ai) and the run report.
/// </summary>
public sealed class FormFillRepository : IFormFillRepository
{
    public const string SourcePrefix = "KI-Lauf ";

    private const string SelectGroupKeys = """
        SELECT g."LemmaKey"
        FROM "unshackled-word"."LemmaFormGroups" g
        WHERE 1=1
            AND g."Language" = @Language
            AND (@PartOfSpeech::text IS NULL OR g."PartOfSpeech" = @PartOfSpeech)
            AND (@LemmaKey::text IS NULL OR g."LemmaKey" = @LemmaKey)
        ORDER BY (g."CountNt" + g."CountOt" + g."CountLxxConfirmed") DESC
               , g."LemmaKey" COLLATE "C"
        """;

    private const string SelectAnsweredNone = """
        SELECT DISTINCT i."LemmaKey", i."Code"
        FROM "unshackled-word"."LemmaFormFillRunItems" i
        WHERE 1=1
            AND i."Kind" = 'null'
            AND (@LemmaKey::text IS NULL OR i."LemmaKey" = @LemmaKey)
        """;

    private const string UpsertItem = """
        INSERT INTO "unshackled-word"."LemmaFormFillRunItems" ("AgentRunId", "LemmaKey", "Code", "Kind", "Form", "Reason")
        VALUES (@RunId, @LemmaKey, @Code, @Kind, @Form, @Reason)
        ON CONFLICT ("AgentRunId", "LemmaKey", "Code") DO UPDATE
            SET "Kind" = EXCLUDED."Kind", "Form" = EXCLUDED."Form", "Reason" = EXCLUDED."Reason", "CreatedAt" = now()
        """;

    private const string SelectItems = """
        SELECT i."LemmaKey", i."Code", i."Kind", i."Form", i."Reason"
        FROM "unshackled-word"."LemmaFormFillRunItems" i
        WHERE i."AgentRunId" = @RunId
        ORDER BY i."LemmaKey" COLLATE "C", i."Code" COLLATE "C"
        """;

    private const string SelectProposals = """
        SELECT a."Id" AS "AdditionId", a."LemmaKey", a."Code", a."Form", a."Status", a."Origin"
        FROM "unshackled-word"."LemmaFormAdditions" a
        WHERE a."AgentRunId" = @RunId
        ORDER BY a."LemmaKey" COLLATE "C", a."Code" COLLATE "C", a."FormKey" COLLATE "C"
        """;

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ILemmaFormsReadRepository _groups;
    private readonly IGrammarFormAdditionRepository _additions;

    public FormFillRepository(IDbConnectionFactory connectionFactory, ILemmaFormsReadRepository groups, IGrammarFormAdditionRepository additions)
    {
        _connectionFactory = connectionFactory;
        _groups = groups;
        _additions = additions;
    }

    /// <summary>
    /// The packages of a run: up to <paramref name="limit"/> lemma groups with at least one empty slot in the selected tables, most frequent first
    /// (<paramref name="lemmaKey"/> narrows to one group). Groups in <paramref name="handled"/> (already answered by this run, see <see cref="GetHandledGroupsAsync"/>)
    /// count towards the limit but are not asked again, so a resume continues with the groups the run has not reached instead of re-asking its null answers or
    /// moving on past the group cap. Slots any form-fill run answered null ("no such form") are skipped unless <paramref name="includeRejected"/> (re-ask), and a group
    /// left without a slot is not planned and does not count towards the limit.
    /// </summary>
    public async Task<List<FormFillGroupPlan>> PlanAsync(UnshackledWord.Application.Features.GrammarForms.Glosses.FormGlossSelection selection, FormFillTableFilter? filter, int limit, bool includeRejected, string? lemmaKey = null,
        IReadOnlySet<string>? handled = null, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var keys = (await connection.QueryAsync<string>(new CommandDefinition(SelectGroupKeys,
            new { selection.Language, selection.PartOfSpeech, LemmaKey = lemmaKey }, cancellationToken: token, commandTimeout: 120))).ToList();
        var answeredNone = includeRejected ? null : await GetAnsweredNoneAsync(connection, lemmaKey, token);
        var plans = new List<FormFillGroupPlan>();
        var counted = 0;

        foreach (var key in keys)
        {
            if (counted >= limit)
            {
                break;
            }

            if (handled is not null && handled.Contains(key))
            {
                counted++;
                continue;
            }

            if (await PlanGroupAsync(key, filter, includeRejected, answeredNone?.GetValueOrDefault(key), token) is { Slots.Count: > 0 } plan)
            {
                plans.Add(plan);
                counted++;
            }
        }

        return plans;
    }

    /// <summary>The codes per lemma group that any form-fill run answered null (report items of kind null).</summary>
    private static async Task<Dictionary<string, HashSet<string>>> GetAnsweredNoneAsync(System.Data.IDbConnection connection, string? lemmaKey, CancellationToken token)
    {
        var rows = await connection.QueryAsync<(string LemmaKey, string Code)>(new CommandDefinition(SelectAnsweredNone, new { LemmaKey = lemmaKey }, cancellationToken: token,
            commandTimeout: 120));

        return rows
            .GroupBy(r => r.LemmaKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(r => r.Code).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    /// <summary>The lemma groups a run has answered already: a report item or an addition with its run id.</summary>
    public async Task<HashSet<string>> GetHandledGroupsAsync(int runId, CancellationToken token = default)
    {
        const string sql = """
            SELECT i."LemmaKey"
            FROM "unshackled-word"."LemmaFormFillRunItems" i
            WHERE 1=1
                AND i."AgentRunId" = @RunId
            UNION
            SELECT a."LemmaKey"
            FROM "unshackled-word"."LemmaFormAdditions" a
            WHERE 1=1
                AND a."AgentRunId" = @RunId
            """;

        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return (await connection.QueryAsync<string>(new CommandDefinition(sql, new { RunId = runId }, cancellationToken: token))).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<FormFillGroupPlan?> PlanGroupAsync(string lemmaKey, FormFillTableFilter? filter, bool includeRejected, IReadOnlySet<string>? answeredNone = null,
        CancellationToken token = default)
    {
        var group = await _groups.FindGroupAsync(lemmaKey, token);

        if (group is null)
        {
            return null;
        }

        var forms = await _groups.GetFormsAsync(group.Id, token);
        var additions = await _additions.ListAsync(lemmaKey, token);
        var sections = ParadigmLayoutBuilder.Build(forms, group.PartOfSpeech);
        var slots = FormFillSlots.Derive(sections, group.Language, group.PartOfSpeech, filter, additions, includeRejected, answeredNone);

        if (slots.Count == 0)
        {
            return new FormFillGroupPlan(group, [], [], [], new HashSet<(string, string)>(), new HashSet<(string, string)>());
        }

        var attestedRows = forms.Where(f => f.Corpus != LemmaFormCorpus.Added && f.Status == LemmaFormStatus.Confirmed && string.IsNullOrEmpty(f.Suffix)).ToList();
        var attested = attestedRows
            .GroupBy(f => f.Code)
            .Select(g => g.OrderByDescending(f => f.Occurrences).First())
            .OrderBy(f => f.Code, StringComparer.Ordinal)
            .Select(f => new FormFillKnownForm(f.Code, FormFillSlots.Label(f.Code, group.Language, group.PartOfSpeech), f.Form))
            .ToList();
        var confirmed = additions
            .Where(a => a.Status == GrammarFormAdditionStatus.Confirmed && a.Suffix.Length == 0)
            .OrderBy(a => a.Code, StringComparer.Ordinal)
            .Select(a => new FormFillKnownForm(a.Code, FormFillSlots.Label(a.Code, group.Language, group.PartOfSpeech), a.Form))
            .ToList();
        var attestedKeys = attestedRows.Select(f => (f.Code, f.FormKey)).ToHashSet();
        var additionKeys = additions.Where(a => a.Suffix.Length == 0).Select(a => (a.Code, a.FormKey)).ToHashSet();

        return new FormFillGroupPlan(group, attested, confirmed, slots, attestedKeys, additionKeys);
    }

    public async Task<bool> AddProposalAsync(string lemmaKey, GrammarFormAdditionCandidate candidate, int agentRunId, int aiUserId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        try
        {
            await GrammarFormAdditionRepository.InsertAsync(connection, transaction, lemmaKey, candidate, SourcePrefix + agentRunId, aiUserId, token,
                GrammarFormAdditionStatus.Proposed, GrammarFormAdditionOrigin.Ai, agentRunId);
            transaction.Commit();

            return true;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    public async Task SetItemAsync(int runId, string lemmaKey, string code, string kind, string? form, string? reason, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(UpsertItem, new { RunId = runId, LemmaKey = lemmaKey, Code = Cut(code, 30), Kind = kind, Form = form, Reason = reason },
            cancellationToken: token));
    }

    public async Task SetTableFilterAsync(int runId, FormFillTableFilter? filter, CancellationToken token = default)
    {
        const string sql = """
            INSERT INTO "unshackled-word"."LemmaFormFillRuns" ("AgentRunId", "TableFilter")
            VALUES (@RunId, @TableFilter)
            ON CONFLICT ("AgentRunId") DO UPDATE SET "TableFilter" = EXCLUDED."TableFilter"
            """;

        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(sql, new { RunId = runId, TableFilter = filter?.Pattern }, cancellationToken: token));
    }

    public async Task<FormFillTableFilter?> GetTableFilterAsync(int runId, CancellationToken token = default)
    {
        const string sql = """
            SELECT "TableFilter"
            FROM "unshackled-word"."LemmaFormFillRuns"
            WHERE "AgentRunId" = @RunId
            """;

        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var pattern = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(sql, new { RunId = runId }, cancellationToken: token));

        return FormFillTableFilter.TryParse(pattern, out var filter, out _) ? filter : null;
    }

    public async Task<FormFillRunReportResponse> GetReportAsync(int runId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var items = (await connection.QueryAsync<FormFillRunItem>(new CommandDefinition(SelectItems, new { RunId = runId }, cancellationToken: token))).ToList();
        var proposals = (await connection.QueryAsync<FormFillRunProposal>(new CommandDefinition(SelectProposals, new { RunId = runId }, cancellationToken: token))).ToList();
        var filter = await GetTableFilterAsync(runId, token);

        return new FormFillRunReportResponse
        {
            RunId = runId,
            TableFilter = filter?.Pattern,
            Proposed = proposals.Count,
            Nulls = items.Count(i => i.Kind == FormFillItemKind.Null),
            Rejected = items.Count(i => i.Kind == FormFillItemKind.Rejected),
            Extras = items.Count(i => i.Kind == FormFillItemKind.Extra),
            ReviewConfirmed = proposals.Count(p => p.Status == GrammarFormAdditionStatus.Confirmed && p.Origin == GrammarFormAdditionOrigin.Ai),
            ReviewEdited = proposals.Count(p => p.Status == GrammarFormAdditionStatus.Confirmed && p.Origin == GrammarFormAdditionOrigin.Human),
            ReviewRejected = proposals.Count(p => p.Status == GrammarFormAdditionStatus.Rejected),
            Proposals = proposals,
            Items = items,
        };
    }

    private static string Cut(string value, int length) => value.Length <= length ? value : value[..length];
}
