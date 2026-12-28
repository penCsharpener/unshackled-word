using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;

namespace UnshackledWord.Infrastructure.Lxx;

/// <summary>Dapper bulk reads for the LXX equivalents of MACULA and the write of their derived columns (roadmap 0043.2/0043.3, migration 0087).</summary>
public sealed class LxxEquivalentRepository : ILxxEquivalentRepository
{
    private const int CommandTimeout = 300;

    private readonly IDbConnectionFactory _factory;

    public LxxEquivalentRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyDictionary<string, LxxEquivalentStepWord>> GetTokenStepWordsAsync(CancellationToken token = default)
        => (await QueryAsync<(string Id, int StepWordId, int LxxRefId, string Hebrew)>(LxxEquivalentSql.TokenStepWords, token))
            .ToDictionary(r => r.Id, r => new LxxEquivalentStepWord(r.StepWordId, r.LxxRefId, r.Hebrew), StringComparer.Ordinal);

    public async Task<IReadOnlyList<LxxEquivalentVerseWord>> GetWordsAsync(CancellationToken token = default)
        => await QueryAsync<LxxEquivalentVerseWord>(LxxEquivalentSql.Words, token, new { From = 0, To = int.MaxValue });

    public async Task<IReadOnlyList<LxxEquivalentVerseWord>> GetWordsAsync(int bibleBookId, CancellationToken token = default)
        => await QueryAsync<LxxEquivalentVerseWord>(LxxEquivalentSql.Words, token, new { From = bibleBookId * 1_000_000, To = (bibleBookId + 1) * 1_000_000 });

    public async Task<bool> HasInputAsync(CancellationToken token = default)
        => (await QueryAsync<bool>(LxxEquivalentSql.HasInput, token)).Single();

    public async Task<IReadOnlyList<LxxEquivalentToken>> GetTokensAsync(int bibleBookId, CancellationToken token = default)
        => await QueryAsync<LxxEquivalentToken>(LxxEquivalentSql.Tokens, token, new { BibleBookId = (short)bibleBookId });

    public async Task<int> SaveAsync(IReadOnlyList<LxxEquivalentValue> values, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.ExecuteAsync(new CommandDefinition(LxxEquivalentSql.Save, new
        {
            Ids = values.Select(v => v.TokenId).ToArray(),
            Forms = values.Select(v => v.Form).ToArray(),
            Strongs = values.Select(v => v.Strongs).ToArray(),
            WordIds = values.Select(v => v.LxxWordId).ToArray(),
        }, commandTimeout: CommandTimeout, cancellationToken: token));
    }

    public async Task<IReadOnlyDictionary<int, string>> GetTagStrongsAsync(CancellationToken token = default)
        => (await QueryAsync<(int LxxWordId, string Strongs)>(LxxEquivalentSql.TagStrongs, token)).ToDictionary(r => r.LxxWordId, r => r.Strongs);

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<LxxConfirmedHebrewWord>>> GetConfirmedHebrewWordsAsync(CancellationToken token = default)
        => (await QueryAsync<(int LxxWordId, int StepWordId, string Hebrew)>(LxxEquivalentSql.ConfirmedHebrewWords, token))
            .GroupBy(r => r.LxxWordId)
            .ToDictionary(g => g.Key, IReadOnlyList<LxxConfirmedHebrewWord> (g) => g.Select(r => new LxxConfirmedHebrewWord(r.StepWordId, r.Hebrew)).ToList());

    public async Task<IReadOnlyList<TbesgNumber>> GetTbesgNumbersAsync(CancellationToken token = default)
        => await QueryAsync<TbesgNumber>(LxxEquivalentSql.TbesgNumbers, token);

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, CancellationToken token, object? parameters = null)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, commandTimeout: CommandTimeout, cancellationToken: token))).ToList();
    }
}

/// <summary>The SQL of <see cref="LxxEquivalentRepository"/>.</summary>
public static class LxxEquivalentSql
{
    public const string TokenStepWords = """
                                         SELECT m."Id"
                                              , s."Id" AS "StepWordId"
                                              , s."LxxRefId"
                                              , s."Hebrew"
                                         FROM "unshackled-word"."MaculaHebrewTokens" m
                                                  INNER JOIN "unshackled-word"."StepHebrewWords" s ON s."Id" = m."StepWordId"
                                         WHERE 1=1
                                           AND s."LxxRefId" IS NOT NULL
                                         """;

    public const string Words = """
                                SELECT w."Id" AS "LxxWordId"
                                     , v."LxxRefId"
                                     , v."TextForm"
                                     , v."SweteRef"
                                     , w."Greek"
                                FROM "unshackled-word"."LxxWords" w
                                         INNER JOIN "unshackled-word"."LxxVerses" v ON v."Id" = w."LxxVerseId"
                                WHERE 1=1
                                  AND v."LxxRefId" >= @From
                                  AND v."LxxRefId" < @To
                                ORDER BY v."SortOrder", w."Position"
                                """;

    public const string HasInput = """
                                   SELECT EXISTS (SELECT 1 FROM "unshackled-word"."MaculaHebrewTokens" m WHERE m."LxxSourceForm" IS NOT NULL)
                                      AND EXISTS (SELECT 1 FROM "unshackled-word"."LxxVerses" v WHERE v."LxxRefId" IS NOT NULL)
                                      AND EXISTS (SELECT 1 FROM "unshackled-word"."StepStrongsLexicon" l WHERE l."LanguageId" = 2)
                                   """;

    public const string Tokens = """
                                 SELECT m."Id"               AS "TokenId"
                                      , m."Class"
                                      , s."LxxRefId"
                                      , m."LxxSourceForm"    AS "SourceForm"
                                      , m."LxxSourceStrongs" AS "SourceStrongs"
                                      , m."LxxForm"          AS "Form"
                                      , m."LxxStrongs"       AS "Strongs"
                                      , m."LxxWordId"
                                 FROM "unshackled-word"."MaculaHebrewTokens" m
                                          LEFT JOIN "unshackled-word"."StepHebrewWords" s ON s."Id" = m."StepWordId"
                                 WHERE 1=1
                                   AND m."BibleBookId" = @BibleBookId
                                   AND (m."LxxSourceForm" IS NOT NULL OR m."LxxForm" IS NOT NULL)
                                 """;

    public const string Save = """
                               UPDATE "unshackled-word"."MaculaHebrewTokens" m
                               SET "LxxForm"    = u."Form"
                                 , "LxxStrongs" = u."Strongs"
                                 , "LxxWordId"  = u."WordId"
                               FROM unnest(@Ids::varchar[], @Forms::varchar[], @Strongs::varchar[], @WordIds::int4[]) AS u ("Id", "Form", "Strongs", "WordId")
                               WHERE m."Id" = u."Id"
                               """;

    public const string TagStrongs = """
                                     SELECT t."LxxWordId"
                                          , t."Strongs"
                                     FROM "unshackled-word"."LxxWordTags" t
                                     WHERE 1=1
                                     """;

    public const string ConfirmedHebrewWords = """
                                               SELECT k."LxxWordId"
                                                    , k."StepHebrewWordId" AS "StepWordId"
                                                    , s."Hebrew"
                                               FROM "unshackled-word"."LxxHebrewLinks" k
                                                        INNER JOIN "unshackled-word"."StepHebrewWords" s ON s."Id" = k."StepHebrewWordId"
                                               WHERE 1=1
                                                 AND k."Status" = 'confirmed'
                                               ORDER BY k."LxxWordId", s."LxxRefId", s."PositionInVerse", s."Id"
                                               """;

    public const string TbesgNumbers = """
                                       SELECT l."Number"
                                            , l."OriginalWord"       AS "Lemma"
                                            , l."DisambiguatedExtra" AS "Note"
                                       FROM "unshackled-word"."StepStrongsLexicon" l
                                       WHERE 1=1
                                         AND l."LanguageId" = 2
                                       ORDER BY l."Number", l."Extra"
                                       """;
}
