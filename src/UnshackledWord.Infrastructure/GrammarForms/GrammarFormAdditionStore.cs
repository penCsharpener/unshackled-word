using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;

namespace UnshackledWord.Infrastructure.GrammarForms;

/// <summary>
/// The SQL of <c>LemmaFormAdditions</c> (roadmap 0037.6b) on a given connection and transaction, shared by the rebuild, the addition repository and the seed import:
/// reading the additions and copying them into <c>LemmaForms</c> as <c>Corpus = added</c>.
/// </summary>
public static class GrammarFormAdditionStore
{
    public const string SelectColumns = """
                                        a."Id"
                                        , a."LemmaKey"
                                        , a."Strongs"
                                        , a."Code"
                                        , a."Suffix"
                                        , a."Form"
                                        , a."FormKey"
                                        , a."Source"
                                        , a."UserId"
                                        , a."CreatedAt"
                                        , a."UpdatedAt"
                                        , a."Status"
                                        , a."Origin"
                                        , a."AgentRunId"
                                        """;

    /// <summary>Dapper row of <c>LemmaFormAdditions</c> (settable properties: Npgsql reads timestamptz as DateTime), with the group's language when joined.</summary>
    internal sealed class AdditionRow
    {
        public int Id { get; set; }
        public string LemmaKey { get; set; } = string.Empty;
        public string Strongs { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Suffix { get; set; } = string.Empty;
        public string Form { get; set; } = string.Empty;
        public string FormKey { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public int? UserId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string Status { get; set; } = GrammarFormAdditionStatus.Confirmed;
        public string Origin { get; set; } = GrammarFormAdditionOrigin.Human;
        public int? AgentRunId { get; set; }
        public string Language { get; set; } = string.Empty;

        public GrammarFormAddition ToAddition() => new(Id, LemmaKey, Strongs, Code, Suffix, Form, FormKey, Source, UserId,
            new DateTimeOffset(DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc)), new DateTimeOffset(DateTime.SpecifyKind(UpdatedAt, DateTimeKind.Utc)), Status, Origin,
            AgentRunId);
    }

    /// <summary>
    /// Replaces the <c>added</c> rows of the groups with these lemma keys (all groups when null) by their confirmed additions (proposed and rejected ones are never
    /// copied, roadmap 0037.10); an addition whose code, suffix and form key
    /// are attested in the group (a confirmed row; proposed LXX tags do not count) is not copied (the attested row shows the form), one whose group does not exist waits for the next rebuild. Returns the rows written.
    /// </summary>
    public static async Task<int> RefreshAddedRowsAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyCollection<string>? lemmaKeys, CancellationToken token = default)
    {
        if (lemmaKeys is { Count: 0 })
        {
            return 0;
        }

        await GrammarFormsRepository.LockFormWritesAsync(connection, transaction, token);

        const string delete = """
                              DELETE FROM "unshackled-word"."LemmaForms" f
                              USING "unshackled-word"."LemmaFormGroups" g
                              WHERE 1=1
                                  AND g."Id" = f."GroupId"
                                  AND f."Corpus" = 'added'
                                  AND (@All OR g."LemmaKey" = ANY(@LemmaKeys))
                              """;

        const string select = $"""
                               SELECT {SelectColumns}
                                    , g."Language"
                               FROM "unshackled-word"."LemmaFormAdditions" a
                                   JOIN "unshackled-word"."LemmaFormGroups" g ON g."LemmaKey" = a."LemmaKey"
                               WHERE 1=1
                                   AND (@All OR a."LemmaKey" = ANY(@LemmaKeys))
                                   AND a."Status" = 'confirmed'
                                   AND NOT EXISTS (
                                       SELECT 1
                                       FROM "unshackled-word"."LemmaForms" f
                                       WHERE 1=1
                                           AND f."GroupId" = g."Id"
                                           AND f."Corpus" <> 'added'
                                           AND f."Status" = 'confirmed'
                                           AND f."Code" = a."Code"
                                           AND f."FormKey" = a."FormKey"
                                           AND f."Suffix" IS NOT DISTINCT FROM NULLIF(a."Suffix", '')
                                   )
                               ORDER BY a."LemmaKey", a."Code", a."Suffix", a."FormKey"
                               """;

        var args = new { All = lemmaKeys is null, LemmaKeys = lemmaKeys?.ToArray() ?? [] };
        await connection.ExecuteAsync(new CommandDefinition(delete, args, transaction, GrammarFormsRepository.CommandTimeoutSeconds, cancellationToken: token));

        var additions = await connection.QueryAsync<AdditionRow>(new CommandDefinition(select, args, transaction, GrammarFormsRepository.CommandTimeoutSeconds,
            cancellationToken: token));
        var rows = additions
            .Select(a => GrammarFormAdditionRules.ToRow(a.ToAddition(), a.Language))
            .OfType<LemmaFormRow>()
            .ToList();

        return rows.Count == 0 ? 0 : await GrammarFormsRepository.InsertFormsAsync(connection, transaction, rows, token);
    }

    /// <summary>Additions of one lemma key (all when null) on a connection.</summary>
    public static async Task<IReadOnlyList<GrammarFormAddition>> ListAsync(IDbConnection connection, IDbTransaction? transaction, string? lemmaKey, CancellationToken token = default)
    {
        const string sql = $"""
                            SELECT {SelectColumns}
                            FROM "unshackled-word"."LemmaFormAdditions" a
                            WHERE 1=1
                                AND (@LemmaKey::text IS NULL OR a."LemmaKey" = @LemmaKey)
                            ORDER BY a."LemmaKey", a."Code", a."Suffix", a."FormKey"
                            """;

        var rows = await connection.QueryAsync<AdditionRow>(new CommandDefinition(sql, new { LemmaKey = lemmaKey }, transaction, cancellationToken: token));

        return rows.Select(r => r.ToAddition()).ToList();
    }

    /// <summary>Additions (confirmed or proposed; rejected ones are done) whose code, suffix and form key are attested in their group, with the occurrences of the attested rows.</summary>
    public static async Task<IReadOnlyList<AttestedAddition>> GetAttestedAsync(IDbConnectionFactory factory, CancellationToken token = default)
    {
        const string sql = """
                           SELECT a."Id"
                                , a."LemmaKey"
                                , a."Code"
                                , a."Suffix"
                                , a."Form"
                                , sum(f."Occurrences")::int4 AS "Occurrences"
                           FROM "unshackled-word"."LemmaFormAdditions" a
                               JOIN "unshackled-word"."LemmaFormGroups" g ON g."LemmaKey" = a."LemmaKey"
                               JOIN "unshackled-word"."LemmaForms" f ON f."GroupId" = g."Id"
                                                                    AND f."Corpus" <> 'added'
                                                                    AND f."Status" = 'confirmed'
                                                                    AND f."Code" = a."Code"
                                                                    AND f."FormKey" = a."FormKey"
                                                                    AND f."Suffix" IS NOT DISTINCT FROM NULLIF(a."Suffix", '')
                           WHERE 1=1
                               AND a."Status" <> 'rejected'
                           GROUP BY a."Id", a."LemmaKey", a."Code", a."Suffix", a."Form"
                           ORDER BY a."LemmaKey", a."Code", a."Suffix", a."Form"
                           """;

        using var connection = await factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<AttestedAddition>(new CommandDefinition(sql, cancellationToken: token));

        return rows.ToList();
    }
}
