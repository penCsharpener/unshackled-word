using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;

namespace UnshackledWord.Infrastructure.Lxx;

/// <summary>Dapper bulk reads for the LXX equivalents of MACULA (roadmap 0043.2). Read-only. The SQL is public for the database tests.</summary>
public sealed class LxxEquivalentRepository : ILxxEquivalentRepository
{
    private readonly IDbConnectionFactory _factory;

    public LxxEquivalentRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyDictionary<string, int>> GetTokenVerseKeysAsync(CancellationToken token = default)
        => (await QueryAsync<(string Id, int LxxRefId)>(LxxEquivalentSql.TokenVerseKeys, token)).ToDictionary(r => r.Id, r => r.LxxRefId, StringComparer.Ordinal);

    public async Task<IReadOnlyList<LxxEquivalentVerseWord>> GetWordsAsync(CancellationToken token = default)
        => await QueryAsync<LxxEquivalentVerseWord>(LxxEquivalentSql.Words, token);

    public async Task<IReadOnlyDictionary<int, string>> GetTagStrongsAsync(CancellationToken token = default)
        => (await QueryAsync<(int LxxWordId, string Strongs)>(LxxEquivalentSql.TagStrongs, token)).ToDictionary(r => r.LxxWordId, r => r.Strongs);

    public async Task<IReadOnlyList<TbesgNumber>> GetTbesgNumbersAsync(CancellationToken token = default)
        => await QueryAsync<TbesgNumber>(LxxEquivalentSql.TbesgNumbers, token);

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<T>(new CommandDefinition(sql, commandTimeout: 300, cancellationToken: token))).ToList();
    }
}

/// <summary>The SQL of <see cref="LxxEquivalentRepository"/>.</summary>
public static class LxxEquivalentSql
{
    public const string TokenVerseKeys = """
                                         SELECT m."Id"
                                              , s."LxxRefId"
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
                                  AND v."LxxRefId" IS NOT NULL
                                ORDER BY v."SortOrder", w."Position"
                                """;

    public const string TagStrongs = """
                                     SELECT t."LxxWordId"
                                          , t."Strongs"
                                     FROM "unshackled-word"."LxxWordTags" t
                                     WHERE 1=1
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
