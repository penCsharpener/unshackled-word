using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.GrammarForms.Glosses;

/// <summary>Dapper access of the <c>form-gloss</c> runs (roadmap 0037.7): the selection of codes without gloss, the proposal writes and the run report.</summary>
public sealed partial class FormGlossRepository : IFormGlossRepository
{
    // Codes of confirmed rows (nt, ot, confirmed lxx, added) of the selected groups that have no proposed or confirmed gloss; codes a former run rejected are left out
    // unless asked for. Codes found only in proposed LXX rows are not glossed (their tagging is not reviewed). Groups most frequent first, at most @Limit; per code the
    // first row is its most frequent spelling (the example). German context: accepted vocab meanings and the German Strong's definition of the base number.
    private const string SelectCandidates = """
        WITH "Open" AS
        (
            SELECT f."GroupId"
                 , f."Code"
                 , COALESCE(f."Suffix", '') AS "Suffix"
                 , f."ParadigmGroup"
                 , f."Tense"
                 , f."Voice"
                 , f."Mood"
                 , f."Person"
                 , f."Number"
                 , f."Gender"
                 , f."Case"
                 , f."Degree"
                 , f."Stem"
                 , f."HebrewForm"
                 , f."State"
                 , f."Form"
                 , f."Occurrences"
            FROM "unshackled-word"."LemmaForms" f
                JOIN "unshackled-word"."LemmaFormGroups" g ON g."Id" = f."GroupId"
            WHERE 1=1
                AND g."Language" = @Language
                AND (@PartOfSpeech::text IS NULL OR g."PartOfSpeech" = @PartOfSpeech)
                AND (@LemmaKey::text IS NULL OR g."LemmaKey" = @LemmaKey)
                AND f."Status" = 'confirmed'
                AND NOT EXISTS
                (
                    SELECT 1
                    FROM "unshackled-word"."LemmaFormGlosses" x
                    WHERE 1=1
                        AND x."LemmaKey" = g."LemmaKey"
                        AND x."Code" = f."Code"
                        AND x."Suffix" = COALESCE(f."Suffix", '')
                        AND (x."Status" IN ('proposed', 'confirmed') OR x."Source" = 'human' OR (x."Status" = 'rejected' AND NOT @IncludeRejected))
                )
                AND
                (
                    @IncludeRejected
                    OR NOT EXISTS
                    (
                        SELECT 1
                        FROM "unshackled-word"."LemmaFormGlossRunItems" i
                        WHERE 1=1
                            AND i."LemmaKey" = g."LemmaKey"
                            AND i."Code" = f."Code"
                            AND i."Suffix" = COALESCE(f."Suffix", '')
                    )
                )
        )
        , "Groups" AS
        (
            SELECT g."Id"
                 , g."LemmaKey"
                 , g."Lemma"
                 , g."Language"
                 , g."PartOfSpeech"
                 , g."BaseStrongs"
                 , (g."CountNt" + g."CountOt" + g."CountLxxConfirmed")::int8 AS "Frequency"
            FROM "unshackled-word"."LemmaFormGroups" g
            WHERE EXISTS (SELECT 1 FROM "Open" o WHERE o."GroupId" = g."Id")
            ORDER BY "Frequency" DESC
                   , g."LemmaKey" COLLATE "C"
            LIMIT @Limit
        )
        SELECT gr."LemmaKey"
             , gr."Lemma"
             , gr."Language"
             , gr."PartOfSpeech"
             , gr."BaseStrongs"
             , gr."Frequency"
             , o."Code"
             , o."Suffix"
             , o."ParadigmGroup"
             , o."Tense"
             , o."Voice"
             , o."Mood"
             , o."Person"
             , o."Number"
             , o."Gender"
             , o."Case"
             , o."Degree"
             , o."Stem"
             , o."HebrewForm"
             , o."State"
             , o."Form"
             , (
                   SELECT string_agg(m."German", E'\u001F' ORDER BY m."Rank")
                   FROM "unshackled-word"."VocabStrongs" vs
                       JOIN "unshackled-word"."VocabMeanings" m ON m."VocabEntryId" = vs."VocabEntryId"
                   WHERE 1=1
                       AND vs."StrongsKey" = gr."BaseStrongs"
                       AND m."IsAccepted"
               ) AS "Meanings"
             , (
                   SELECT t."Text"
                   FROM "unshackled-word"."StrongsGermanTexts" t
                   WHERE 1=1
                       AND t."Key" = gr."BaseStrongs"
                       AND t."Kind" = 'strongsDef'
                   ORDER BY (t."Status" = 'approved') DESC
                   LIMIT 1
               ) AS "GermanDefinition"
        FROM "Groups" gr
            JOIN "Open" o ON o."GroupId" = gr."Id"
        ORDER BY gr."Frequency" DESC
               , gr."LemmaKey" COLLATE "C"
               , o."ParadigmGroup"
               , o."Code" COLLATE "C"
               , o."Suffix"
               , o."Occurrences" DESC
        """;

    // Never touches a confirmed or human gloss; a proposed or rejected AI gloss is replaced by the new proposal.
    private const string UpsertProposal = """
        INSERT INTO "unshackled-word"."LemmaFormGlosses" ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId", "AgentRunId", "UpdatedAt")
        VALUES (@LemmaKey, @Code, @Suffix, @Gloss, 'proposed', 'ai', @UserId, @AgentRunId, now())
        ON CONFLICT ("LemmaKey", "Code", "Suffix") DO UPDATE
            SET "Gloss"      = EXCLUDED."Gloss"
              , "Status"     = 'proposed'
              , "UserId"     = EXCLUDED."UserId"
              , "AgentRunId" = EXCLUDED."AgentRunId"
              , "UpdatedAt"  = now()
            WHERE 1=1
                AND "LemmaFormGlosses"."Status" <> 'confirmed'
                AND "LemmaFormGlosses"."Source" = 'ai'
        """;

    private const string UpsertItem = """
        INSERT INTO "unshackled-word"."LemmaFormGlossRunItems" ("AgentRunId", "LemmaKey", "Code", "Suffix", "Reason")
        VALUES (@RunId, @LemmaKey, @Code, @Suffix, @Reason)
        ON CONFLICT ("AgentRunId", "LemmaKey", "Code", "Suffix") DO UPDATE
            SET "Reason" = EXCLUDED."Reason", "CreatedAt" = now()
        """;

    private const string SelectItems = """
        SELECT i."LemmaKey", i."Code", i."Suffix", i."Reason"
        FROM "unshackled-word"."LemmaFormGlossRunItems" i
        WHERE i."AgentRunId" = @RunId
        ORDER BY i."LemmaKey" COLLATE "C", i."Code" COLLATE "C", i."Suffix"
        """;

    private const string SelectProposals = """
        SELECT x."LemmaKey", x."Code", x."Suffix", x."Gloss"
        FROM "unshackled-word"."LemmaFormGlosses" x
        WHERE 1=1
            AND x."AgentRunId" = @RunId
            AND x."Status" = 'proposed'
        ORDER BY x."LemmaKey" COLLATE "C", x."Code" COLLATE "C", x."Suffix"
        """;

    private readonly IDbConnectionFactory _connectionFactory;

    public FormGlossRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>The packages of a run: up to <paramref name="limit"/> lemma groups with codes without gloss, most frequent first (<paramref name="lemmaKey"/> narrows to one group).</summary>
    public async Task<List<FormGlossGroupPlan>> PlanAsync(FormGlossSelection selection, int limit, bool includeRejected, string? lemmaKey = null, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<FormGlossCandidateRow>(new CommandDefinition(SelectCandidates, new
        {
            selection.Language,
            selection.PartOfSpeech,
            LemmaKey = lemmaKey,
            Limit = limit,
            IncludeRejected = includeRejected,
        }, cancellationToken: token, commandTimeout: 120));

        return FormGlossPackage.Plans(rows);
    }

    public async Task<bool> UpsertProposalAsync(FormGlossProposal proposal, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return await connection.ExecuteAsync(new CommandDefinition(UpsertProposal, proposal, cancellationToken: token)) > 0;
    }

    public async Task SetItemAsync(int runId, string lemmaKey, string code, string suffix, string reason, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(UpsertItem, new
        {
            RunId = runId,
            LemmaKey = lemmaKey,
            Code = Cut(code, 30),
            Suffix = Cut(suffix, 4),
            Reason = reason,
        }, cancellationToken: token));
    }

    public async Task<FormGlossRunReportResponse> GetReportAsync(int runId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var items = (await connection.QueryAsync<FormGlossRunItem>(new CommandDefinition(SelectItems, new { RunId = runId }, cancellationToken: token))).ToList();
        var proposals = (await connection.QueryAsync<FormGlossRunProposal>(new CommandDefinition(SelectProposals, new { RunId = runId }, cancellationToken: token))).ToList();

        return new FormGlossRunReportResponse { RunId = runId, Proposed = proposals.Count, Rejected = items.Count, Proposals = proposals, Items = items };
    }

    private static string Cut(string value, int length) => value.Length <= length ? value : value[..length];
}
