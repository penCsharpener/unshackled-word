using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;

namespace UnshackledWord.Infrastructure.Lxx;

/// <summary>Dapper reads of the LXX equivalents of Hebrew words (roadmap 0043.4/0043.5): the derived MACULA columns and our confirmed links, one round trip.</summary>
public sealed class LxxEquivalentReadRepository : ILxxEquivalentReadRepository
{
    private readonly IDbConnectionFactory _factory;

    public LxxEquivalentReadRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<LxxEquivalentRows> GetByStepWordIdsAsync(IReadOnlyCollection<int> stepWordIds, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var grid = await connection.QueryMultipleAsync(new CommandDefinition(LxxEquivalentReadSql.ByStepWordIds, new { StepWordIds = stepWordIds.ToArray() }, cancellationToken: token));
        return new LxxEquivalentRows((await grid.ReadAsync<LxxEquivalentTokenRow>()).ToList(), (await grid.ReadAsync<LxxConfirmedLinkRow>()).ToList());
    }

    public async Task<IReadOnlyList<LxxMaculaLinkRow>> GetMaculaLinksAsync(IReadOnlyCollection<int> lxxWordIds, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<LxxMaculaLinkRow>(new CommandDefinition(LxxEquivalentReadSql.MaculaLinks, new { LxxWordIds = lxxWordIds.ToArray() }, cancellationToken: token))).ToList();
    }
}

/// <summary>The SQL of <see cref="LxxEquivalentReadRepository"/>.</summary>
public static class LxxEquivalentReadSql
{
    /// <summary>
    /// Two result sets: MACULA morphemes with an equivalent, confirmed links. A morpheme whose position is not certain ("LxxWordId" NULL) gets its unit only
    /// when the verse has exactly one (Daniel: the Old Greek, as in the matching). "ReaderHebRefId" as in <see cref="LxxReadSql.Chapter"/>. Parameter StepWordIds.
    /// </summary>
    public const string ByStepWordIds = """
                                        SELECT m."StepWordId"
                                             , m."Text" AS "Original"
                                             , m."LxxForm" AS "Form"
                                             , m."LxxStrongs" AS "Strongs"
                                             , m."LxxWordId"
                                             , t."Strongs" AS "ConfirmedStrongs"
                                             , l."BibleBookId"
                                             , l."Chapter"
                                             , l."Verse"
                                             , l."Subverse"
                                             , COALESCE(rm."HebRefId", l."HebRefId") AS "ReaderHebRefId"
                                             , EXISTS (SELECT 1
                                                       FROM "unshackled-word"."LxxHebrewLinks" k
                                                       WHERE 1=1
                                                         AND k."LxxWordId" = m."LxxWordId"
                                                         AND k."Status" = 'confirmed') AS "LxxWordHasConfirmedLink"
                                        FROM "unshackled-word"."MaculaHebrewTokens" m
                                                 INNER JOIN "unshackled-word"."StepHebrewWords" s ON s."Id" = m."StepWordId"
                                                 LEFT JOIN "unshackled-word"."LxxWords" w ON w."Id" = m."LxxWordId"
                                                 LEFT JOIN "unshackled-word"."LxxWordTags" t ON t."LxxWordId" = m."LxxWordId" AND t."Status" = 'confirmed'
                                                 LEFT JOIN LATERAL (SELECT MIN(v."Id") AS "Id"
                                                                    FROM "unshackled-word"."LxxVerses" v
                                                                    WHERE 1=1
                                                                      AND m."LxxWordId" IS NULL
                                                                      AND v."LxxRefId" = s."LxxRefId"
                                                                      AND v."TextForm" <> 'th'
                                                                    HAVING COUNT(*) = 1) u ON TRUE
                                                 LEFT JOIN "unshackled-word"."LxxVerses" l ON l."Id" = COALESCE(w."LxxVerseId", u."Id")
                                                 LEFT JOIN LATERAL (SELECT MIN(c."HebRefId") AS "HebRefId"
                                                                    FROM "unshackled-word"."BibleVerseCountingMapping" c
                                                                    WHERE c."LxxRefId" = l."LxxRefId") rm ON TRUE
                                        WHERE 1=1
                                          AND m."StepWordId" = ANY(@StepWordIds)
                                          AND m."LxxForm" IS NOT NULL
                                        ORDER BY m."StepWordId", m."WordNo", m."MorphemeNo" NULLS FIRST, m."Id";

                                        SELECT k."StepHebrewWordId" AS "StepWordId"
                                             , k."LxxWordId"
                                             , w."Greek"
                                             , t."Strongs" AS "ConfirmedStrongs"
                                             , l."TextForm"
                                             , l."BibleBookId"
                                             , l."Chapter"
                                             , l."Verse"
                                             , l."Subverse"
                                             , COALESCE(rm."HebRefId", l."HebRefId") AS "ReaderHebRefId"
                                        FROM "unshackled-word"."LxxHebrewLinks" k
                                                 INNER JOIN "unshackled-word"."LxxWords" w ON w."Id" = k."LxxWordId"
                                                 INNER JOIN "unshackled-word"."LxxVerses" l ON l."Id" = w."LxxVerseId"
                                                 LEFT JOIN "unshackled-word"."LxxWordTags" t ON t."LxxWordId" = k."LxxWordId" AND t."Status" = 'confirmed'
                                                 LEFT JOIN LATERAL (SELECT MIN(c."HebRefId") AS "HebRefId"
                                                                    FROM "unshackled-word"."BibleVerseCountingMapping" c
                                                                    WHERE c."LxxRefId" = l."LxxRefId") rm ON TRUE
                                        WHERE 1=1
                                          AND k."StepHebrewWordId" = ANY(@StepWordIds)
                                          AND k."Status" = 'confirmed'
                                          AND EXISTS (SELECT 1 FROM "unshackled-word"."MaculaHebrewTokens")
                                        ORDER BY l."SortOrder", w."Position";
                                        """;

    /// <summary>Pairs of LXX word and Hebrew word from MACULA's certain positions, over the partial index on "LxxWordId". Parameter LxxWordIds.</summary>
    public const string MaculaLinks = """
                                       SELECT DISTINCT m."LxxWordId"
                                                     , m."StepWordId"
                                                     , EXISTS (SELECT 1
                                                               FROM "unshackled-word"."LxxHebrewLinks" k
                                                               WHERE 1=1
                                                                 AND k."LxxWordId" = m."LxxWordId"
                                                                 AND k."Status" = 'confirmed') AS "LxxWordHasConfirmedLink"
                                                     , EXISTS (SELECT 1
                                                               FROM "unshackled-word"."LxxHebrewLinks" k
                                                               WHERE 1=1
                                                                 AND k."StepHebrewWordId" = m."StepWordId"
                                                                 AND k."Status" = 'confirmed') AS "HebrewWordHasConfirmedLink"
                                       FROM "unshackled-word"."MaculaHebrewTokens" m
                                       WHERE 1=1
                                         AND m."LxxWordId" = ANY(@LxxWordIds)
                                         AND m."StepWordId" IS NOT NULL
                                       ORDER BY m."LxxWordId", m."StepWordId"
                                       """;
}
