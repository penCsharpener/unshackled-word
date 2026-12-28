using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Domain.Models.Dbo.Step;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Infrastructure.Lxx;

/// <summary>Dapper reads of the LXX equivalents of Hebrew words (roadmap 0043.4 to 0043.6): the derived MACULA columns and our confirmed links, one round trip.</summary>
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

    public Task<LxxMainWordRows> GetMainWordsOfHebrewAsync(IReadOnlyCollection<string> keys, CancellationToken token = default) =>
        GetMainWordsAsync(LxxEquivalentReadSql.WordIdsOfHebrew, keys, token);

    public Task<LxxMainWordRows> GetMainWordsOfGreekAsync(IReadOnlyCollection<string> keys, CancellationToken token = default) =>
        GetMainWordsAsync(LxxEquivalentReadSql.WordIdsOfGreek, keys, token);

    public async Task<LxxContentShareRow> GetContentShareAsync(IReadOnlyCollection<string> greekKeys, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleAsync<LxxContentShareRow>(new CommandDefinition(LxxEquivalentReadSql.ContentShare,
            new { Keys = greekKeys.ToArray(), LxxEquivalentReadSql.ContentClasses }, cancellationToken: token));
    }

    public async Task<IReadOnlyList<LexiconEntry>> GetLexiconAsync(IReadOnlyCollection<int> numbers, bool hebrew, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        // Aramaic words also use H numbers.
        int[] languageIds = hebrew ? [(int)StrongsLanguage.Hebrew, (int)StrongsLanguage.Aramaic] : [(int)StrongsLanguage.Greek];
        return (await connection.QueryAsync<LexiconEntry>(new CommandDefinition(LxxEquivalentReadSql.Lexicon,
            new { Numbers = numbers.ToArray(), LanguageIds = languageIds }, cancellationToken: token))).ToList();
    }

    private async Task<LxxMainWordRows> GetMainWordsAsync(string wordIdSql, IReadOnlyCollection<string> keys, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var ids = (await connection.QueryAsync<int>(new CommandDefinition(wordIdSql, new { Keys = keys.ToArray(), LxxEquivalentReadSql.ContentClasses }, cancellationToken: token))).ToArray();
        if (ids.Length == 0)
        {
            return new LxxMainWordRows([], []);
        }

        using var grid = await connection.QueryMultipleAsync(new CommandDefinition(LxxEquivalentReadSql.MainWords,
            new { StepWordIds = ids, LxxEquivalentReadSql.ContentClasses }, cancellationToken: token));
        return new LxxMainWordRows((await grid.ReadAsync<LxxMainWordTokenRow>()).ToList(), (await grid.ReadAsync<LxxMainWordLinkRow>()).ToList());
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

    /// <summary>MACULA classes of the content morphemes, the only ones counted per Strong's number.</summary>
    public static readonly string[] ContentClasses = ["noun", "verb", "adj", "adv", "num"];

    /// <summary>Over the index on the root number. Parameter Keys.</summary>
    public const string WordIdsOfHebrew = """
                                          SELECT s."Id"
                                          FROM "unshackled-word"."StepHebrewWords" s
                                          WHERE 1=1
                                            AND split_part(s."RootDisambiguatedStrongsInstance", '_', 1) = ANY(@Keys)
                                          """;

    /// <summary>MACULA's number, a confirmed tag on MACULA's LXX word, a confirmed tag on a linked LXX word. Parameters Keys, ContentClasses.</summary>
    public const string WordIdsOfGreek = """
                                         SELECT m."StepWordId"
                                         FROM "unshackled-word"."MaculaHebrewTokens" m
                                         WHERE 1=1
                                           AND m."LxxStrongs" = ANY(@Keys)
                                           AND m."Class" = ANY(@ContentClasses)
                                           AND m."StepWordId" IS NOT NULL
                                         UNION
                                         SELECT m."StepWordId"
                                         FROM "unshackled-word"."LxxWordTags" t
                                                  INNER JOIN "unshackled-word"."MaculaHebrewTokens" m ON m."LxxWordId" = t."LxxWordId"
                                         WHERE 1=1
                                           AND t."Strongs" = ANY(@Keys)
                                           AND t."Status" = 'confirmed'
                                           AND m."StepWordId" IS NOT NULL
                                         UNION
                                         SELECT k."StepHebrewWordId"
                                         FROM "unshackled-word"."LxxWordTags" t
                                                  INNER JOIN "unshackled-word"."LxxHebrewLinks" k ON k."LxxWordId" = t."LxxWordId"
                                         WHERE 1=1
                                           AND t."Strongs" = ANY(@Keys)
                                           AND t."Status" = 'confirmed'
                                           AND k."Status" = 'confirmed'
                                         """;

    /// <summary>
    /// Two result sets: the content morphemes of the words (a word without one keeps a row), and the confirmed links. Parameters StepWordIds, ContentClasses.
    /// </summary>
    public const string MainWords = """
                                    SELECT s."Id" AS "StepWordId"
                                         , s."LxxRefId"
                                         , split_part(s."RootDisambiguatedStrongsInstance", '_', 1) AS "HebrewStrongs"
                                         , m."Id" IS NOT NULL AS "IsContent"
                                         , m."LxxForm" IS NOT NULL AS "HasForm"
                                         , m."LxxStrongs" AS "Strongs"
                                         , m."LxxWordId"
                                         , t."Strongs" AS "ConfirmedStrongs"
                                         , EXISTS (SELECT 1
                                                   FROM "unshackled-word"."LxxHebrewLinks" k
                                                   WHERE 1=1
                                                     AND k."LxxWordId" = m."LxxWordId"
                                                     AND k."Status" = 'confirmed') AS "LxxWordHasConfirmedLink"
                                    FROM "unshackled-word"."StepHebrewWords" s
                                             LEFT JOIN "unshackled-word"."MaculaHebrewTokens" m ON m."StepWordId" = s."Id" AND m."Class" = ANY(@ContentClasses)
                                             LEFT JOIN "unshackled-word"."LxxWordTags" t ON t."LxxWordId" = m."LxxWordId" AND t."Status" = 'confirmed'
                                    WHERE 1=1
                                      AND s."Id" = ANY(@StepWordIds)
                                    ORDER BY s."Id", m."WordNo", m."MorphemeNo", m."Id";

                                    SELECT k."StepHebrewWordId" AS "StepWordId"
                                         , k."LxxWordId"
                                         , l."TextForm"
                                         , t."Strongs" AS "ConfirmedStrongs"
                                         , t."Morphology"
                                    FROM "unshackled-word"."LxxHebrewLinks" k
                                             INNER JOIN "unshackled-word"."LxxWords" w ON w."Id" = k."LxxWordId"
                                             INNER JOIN "unshackled-word"."LxxVerses" l ON l."Id" = w."LxxVerseId"
                                             LEFT JOIN "unshackled-word"."LxxWordTags" t ON t."LxxWordId" = k."LxxWordId" AND t."Status" = 'confirmed'
                                    WHERE 1=1
                                      AND k."StepHebrewWordId" = ANY(@StepWordIds)
                                      AND k."Status" = 'confirmed'
                                    ORDER BY l."SortOrder", w."Position";
                                    """;

    /// <summary>Parameters Keys, ContentClasses.</summary>
    public const string ContentShare = """
                                       SELECT COUNT(*)::int AS "Total"
                                            , (COUNT(*) FILTER (WHERE m."Class" = ANY(@ContentClasses)))::int AS "Content"
                                       FROM "unshackled-word"."MaculaHebrewTokens" m
                                       WHERE 1=1
                                         AND m."LxxStrongs" = ANY(@Keys)
                                       """;

    /// <summary>Parameters Numbers, LanguageIds.</summary>
    public const string Lexicon = """
                                  SELECT ssl."LanguageId"
                                       , ssl."Number"
                                       , ssl."Extra"
                                       , ssl."OriginalWord"
                                       , ssl."Transliteration"
                                       , ssl."Gloss"
                                  FROM "unshackled-word"."StepStrongsLexicon" ssl
                                  WHERE 1=1
                                    AND ssl."Number" = ANY(@Numbers)
                                    AND ssl."LanguageId" = ANY(@LanguageIds)
                                  ORDER BY ssl."Number", ssl."Extra" NULLS FIRST, ssl."LanguageId"
                                  """;
}
