using System.Data;
using Dapper;
using UnshackledWord.Domain.Models.DataQuality;
using UnshackledWord.Domain.WebApi.DataQuality;

namespace UnshackledWord.Tooling.WebApi.Endpoints.DataQuality;

/// <summary>
/// Word composition checks, group "Wortbildung" (roadmap 0034.14), computed live from <c>StrongsCompositionChecks</c>/<c>StrongsCompositionLinks</c>/<c>StepStrongsLexicon</c>;
/// not part of <c>DqWordFacts</c>, the testament/book facets do not apply. All four are errors (the editor and the AI validator cannot produce them, so every hit is drift
/// from a hand-made row, an old import or a STEP re-import).
/// W1: a check row and its links do not match (outcome <c>links</c> without links of the same status, links without a check row or with another outcome).
/// W2: a component in another language than the word (only <c>borrowedFrom</c> may cross between Greek and Hebrew).
/// W3: a confirmed cycle (A leads over its parts back to A; a self link is a cycle of length 1 and the table forbids it as well).
/// W4: a key of a check row, a parent or a component that is not in <c>StepStrongsLexicon</c> (after a STEP re-import).
/// The write-back conflicts with vocab roots named in 08-api.md are not a check: they need the C# comparer and are listed by the write-back preview.
/// </summary>
internal static class DqCompositionChecks
{
    public const string DriftCheck = "W1";
    public const string LanguageCheck = "W2";
    public const string CycleCheck = "W3";
    public const string MissingKeyCheck = "W4";

    public static readonly string[] Codes = [DriftCheck, LanguageCheck, CycleCheck, MissingKeyCheck];

    public static bool IsCompositionCheck(string code) => Codes.Contains(code);

    public sealed class Row
    {
        public string Lang { get; init; } = string.Empty;
        public string Lemma { get; init; } = string.Empty;
        public string Key { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
    }

    private const string Drift = """
        SELECT left(x."Key", 1) AS "Lang"
             , COALESCE(l."OriginalWord", x."Key") AS "Lemma"
             , x."Key"
             , x."Detail"
        FROM (
            SELECT c."Key"
                 , 'Prüfzeile „Teile“ (' || CASE c."Status" WHEN 'confirmed' THEN 'bestätigt' ELSE 'vorgeschlagen' END || ', ' || c."Source" || ') ohne Teile desselben Zustands' AS "Detail"
            FROM "unshackled-word"."StrongsCompositionChecks" c
            WHERE 1=1
                AND c."Outcome" = 'links'
                AND NOT EXISTS (
                    SELECT 1
                    FROM "unshackled-word"."StrongsCompositionLinks" k
                    WHERE k."ParentKey" = c."Key" AND k."Status" = c."Status"
                )
            UNION ALL
            SELECT k."ParentKey"
                 , 'Teile (' || CASE k."Status" WHEN 'confirmed' THEN 'bestätigt' ELSE 'vorgeschlagen' END || CASE WHEN c."Key" IS NULL THEN ') ohne Prüfzeile' ELSE '), aber die Prüfzeile sagt „' || c."Outcome" || '“' END AS "Detail"
            FROM (
                SELECT DISTINCT k0."ParentKey", k0."Status"
                FROM "unshackled-word"."StrongsCompositionLinks" k0
            ) k
                LEFT JOIN "unshackled-word"."StrongsCompositionChecks" c ON c."Key" = k."ParentKey" AND c."Status" = k."Status"
            WHERE 1=1
                AND (c."Key" IS NULL OR c."Outcome" <> 'links')
        ) x
            LEFT JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = x."Key"
        """;

    private const string Language = """
        SELECT left(k."ParentKey", 1) AS "Lang"
             , COALESCE(l."OriginalWord", k."ParentKey") AS "Lemma"
             , k."ParentKey" AS "Key"
             , 'Teil ' || k."Position" || ' (' || k."Kind" || ', ' || CASE k."Status" WHEN 'confirmed' THEN 'bestätigt' ELSE 'vorgeschlagen' END || ') ' || k."ComponentKey"
                 || ' liegt in einer anderen Sprache als das Wort; nur „borrowedFrom“ darf wechseln' AS "Detail"
        FROM "unshackled-word"."StrongsCompositionLinks" k
            LEFT JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = k."ParentKey"
        WHERE 1=1
            AND k."ComponentKey" IS NOT NULL
            AND left(k."ComponentKey", 1) <> left(k."ParentKey", 1)
            AND k."Kind" <> 'borrowedFrom'
        """;

    private const string Cycle = """
        WITH RECURSIVE edges AS (
            SELECT k."ParentKey" AS "From", k."ComponentKey" AS "To"
            FROM "unshackled-word"."StrongsCompositionLinks" k
            WHERE 1=1
                AND k."Status" = 'confirmed'
                AND k."ComponentKey" IS NOT NULL
        ), walk AS (
            SELECT e."From" AS "Start", e."To" AS "Cur"
            FROM edges e
            WHERE e."From" IN (SELECT "To" FROM edges)
            UNION
            SELECT w."Start", e."To"
            FROM walk w
                JOIN edges e ON e."From" = w."Cur"
        )
        SELECT left(w."Start", 1) AS "Lang"
             , COALESCE(l."OriginalWord", w."Start") AS "Lemma"
             , w."Start" AS "Key"
             , 'Das Wort führt über seine bestätigten Teile wieder zu sich selbst' AS "Detail"
        FROM (SELECT DISTINCT "Start" FROM walk WHERE "Start" = "Cur") w
            LEFT JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = w."Start"
        """;

    private const string Missing = """
        SELECT left(x."Key", 1) AS "Lang"
             , x."Key" AS "Lemma"
             , x."Key"
             , x."Detail"
        FROM (
            SELECT c."Key"
                 , 'Prüfzeile (' || CASE c."Status" WHEN 'confirmed' THEN 'bestätigt' ELSE 'vorgeschlagen' END || ', ' || c."Source" || ') mit Schlüssel ' || c."Key" || ', der im Strong''s-Lexikon fehlt' AS "Detail"
            FROM "unshackled-word"."StrongsCompositionChecks" c
            WHERE NOT EXISTS (SELECT 1 FROM "unshackled-word"."StepStrongsLexicon" l WHERE l."StrongsKey" = c."Key")
            UNION ALL
            SELECT k."ParentKey"
                 , 'Teile (' || CASE k."Status" WHEN 'confirmed' THEN 'bestätigt' ELSE 'vorgeschlagen' END || ') eines Wortes, dessen Schlüssel im Strong''s-Lexikon fehlt'
            FROM (
                SELECT DISTINCT k0."ParentKey", k0."Status"
                FROM "unshackled-word"."StrongsCompositionLinks" k0
            ) k
            WHERE NOT EXISTS (SELECT 1 FROM "unshackled-word"."StepStrongsLexicon" l WHERE l."StrongsKey" = k."ParentKey")
            UNION ALL
            SELECT k."ComponentKey"
                 , 'Teil ' || k."Position" || ' von ' || k."ParentKey" || ' (' || CASE k."Status" WHEN 'confirmed' THEN 'bestätigt' ELSE 'vorgeschlagen' END || ') fehlt im Strong''s-Lexikon'
            FROM "unshackled-word"."StrongsCompositionLinks" k
            WHERE 1=1
                AND k."ComponentKey" IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."StepStrongsLexicon" l WHERE l."StrongsKey" = k."ComponentKey")
        ) x
        """;

    private static string Sql(string code) => code switch
    {
        DriftCheck => Drift,
        LanguageCheck => Language,
        CycleCheck => Cycle,
        MissingKeyCheck => Missing,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Not a word composition check.")
    };

    public static async Task<CheckCount> CountAsync(IDbConnection connection, IDbTransaction? transaction, string code, DqFacets facets, CancellationToken ct)
    {
        var count = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT count(*)::int4 FROM ({Sql(code)}) x", transaction: transaction, cancellationToken: ct));

        return new CheckCount(count, count, null);
    }

    public static async Task<(int Total, List<Finding> Items)> FindingsAsync(
        IDbConnection connection, IDbTransaction? transaction, string code, DqFacets facets, int page, int pageSize, CancellationToken ct)
    {
        var total = (await CountAsync(connection, transaction, code, facets, ct)).Count;
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            $"""
            SELECT * FROM ({Sql(code)}) x
            ORDER BY x."Lang", x."Key" COLLATE "C", x."Detail" COLLATE "C"
            LIMIT @pageSize OFFSET @offset
            """, new { pageSize, offset = (page - 1) * pageSize }, transaction, cancellationToken: ct));

        return (total, [.. rows.Select(r => ToFinding(code, r))]);
    }

    public static Finding ToFinding(string code, Row r) => new()
    {
        Check = code,
        Severity = UnmappedRules.Error,
        Lang = r.Lang,
        Original = r.Lemma,
        Strongs = r.Key,
        Detail = r.Detail,
    };
}
