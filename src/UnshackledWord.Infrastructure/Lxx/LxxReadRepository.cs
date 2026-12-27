using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;

namespace UnshackledWord.Infrastructure.Lxx;

/// <summary>
/// Dapper reads of <c>LxxVerses</c>/<c>LxxWords</c>/<c>LxxWordTags</c> for the reader (roadmap 0028.4, tags 0028.5): the chapter as three result sets in
/// one round trip, tags and their TBESG gloss joined into the words query. Tags of every status are returned; the read services filter by role.
/// </summary>
public sealed class LxxReadRepository : ILxxReadRepository
{
    private readonly IDbConnectionFactory _factory;

    public LxxReadRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<LxxChapterRows> GetByHebRangeAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var grid = await connection.QueryMultipleAsync(new CommandDefinition(LxxReadSql.Chapter, new { FromHebRefId = fromHebRefId, ToHebRefId = toHebRefId }, cancellationToken: token));
        return new LxxChapterRows
        {
            ElbHebRefIds = (await grid.ReadAsync<int>()).ToList(),
            Units = (await grid.ReadAsync<LxxUnitRow>()).ToList(),
            Words = (await grid.ReadAsync<LxxWordRow>()).ToList(),
        };
    }

    public async Task<LxxChapterRows> GetTextByHebRangeAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var grid = await connection.QueryMultipleAsync(new CommandDefinition(LxxReadSql.Text, new { FromHebRefId = fromHebRefId, ToHebRefId = toHebRefId }, cancellationToken: token));
        return new LxxChapterRows
        {
            ElbHebRefIds = (await grid.ReadAsync<int>()).ToList(),
            Units = (await grid.ReadAsync<LxxUnitRow>()).ToList(),
            Words = (await grid.ReadAsync<LxxWordRow>()).ToList(),
        };
    }

    public async Task<LxxWordDetailRow?> GetWordAsync(int lxxWordId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleOrDefaultAsync<LxxWordDetailRow>(new CommandDefinition(LxxReadSql.Word, new { LxxWordId = lxxWordId }, cancellationToken: token));
    }
}

/// <summary>The SQL of <see cref="LxxReadRepository"/>, public so the database tests can run it inside a rolled-back transaction.</summary>
public static class LxxReadSql
{
    private const string VerseIdsAndUnits = """
                                  SELECT v."HebRefId"
                                  FROM "unshackled-word"."Elb1871Verses" v
                                  WHERE 1=1
                                      AND v."HebRefId" BETWEEN @FromHebRefId AND @ToHebRefId
                                  ORDER BY v."HebRefId";

                                  SELECT l."Id"
                                       , l."BibleBookId"
                                       , l."TextForm"
                                       , l."Chapter"
                                       , l."Verse"
                                       , l."Subverse"
                                       , l."SortOrder"
                                       , COALESCE(rm."HebRefId", l."HebRefId") AS "HebRefId"
                                       , l."AfterHebRefId"
                                       , l."MapKind"
                                  FROM "unshackled-word"."LxxVerses" l
                                      LEFT JOIN LATERAL (SELECT MIN(m."HebRefId") AS "HebRefId"
                                                         FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                         WHERE m."LxxRefId" = l."LxxRefId") rm ON TRUE
                                  WHERE 1=1
                                      AND (COALESCE(rm."HebRefId", l."HebRefId") BETWEEN @FromHebRefId AND @ToHebRefId
                                           OR l."AfterHebRefId" BETWEEN @FromHebRefId AND @ToHebRefId)
                                  ORDER BY l."SortOrder";
                                  """;

    /// <summary>
    /// The unit's "HebRefId" is the READER verse: the lowest <c>BibleVerseCountingMapping."HebRefId"</c> of the unit's English <c>LxxRefId</c> (the table comes from the
    /// Elb1871 export, so it follows Elb's counting, e.g. Jes 9,6 = Rahlfs 9:5), falling back to the TVTMS Hebrew ref of the unit.
    /// Three result sets: Elb1871 verse ids, LXX units, words with tag (any status), TBESG gloss and Hebrew link ids (confirmed / proposed arrays, 0028.10). Parameters FromHebRefId, ToHebRefId.</summary>
    public const string Chapter = $$"""
                                  {{VerseIdsAndUnits}}

                                  SELECT w."Id"
                                       , w."LxxVerseId"
                                       , w."Position"
                                       , w."Greek"
                                       , t."Lemma"
                                       , t."Strongs"
                                       , t."Morphology"
                                       , t."Status"
                                       , t."Source"
                                       , g."Gloss"
                                       , COALESCE(hl."Confirmed", '{}'::int4[]) AS "ConfirmedHebrewWordIds"
                                       , COALESCE(hl."Proposed", '{}'::int4[]) AS "ProposedHebrewWordIds"
                                  FROM "unshackled-word"."LxxVerses" l
                                  LEFT JOIN LATERAL (SELECT MIN(m."HebRefId") AS "HebRefId"
                                                     FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                     WHERE m."LxxRefId" = l."LxxRefId") rm ON TRUE
                                  JOIN "unshackled-word"."LxxWords" w ON w."LxxVerseId" = l."Id"
                                  LEFT JOIN "unshackled-word"."LxxWordTags" t ON t."LxxWordId" = w."Id"
                                  LEFT JOIN LATERAL (
                                      SELECT ssl."Gloss"
                                      FROM "unshackled-word"."StepStrongsLexicon" ssl
                                      WHERE 1=1
                                          AND ssl."LanguageId" = 2
                                          AND ssl."Number" = (regexp_match(t."Strongs", '^G([0-9]+)'))[1]::int4
                                      ORDER BY ssl."Extra" IS NOT DISTINCT FROM (regexp_match(t."Strongs", '^G[0-9]+([A-Z])$'))[1] DESC
                                             , COALESCE(ssl."Extra", '') = '' DESC
                                             , ssl."Extra"
                                      LIMIT 1
                                  ) g ON TRUE
                                  LEFT JOIN LATERAL (
                                      SELECT array_agg(k."StepHebrewWordId" ORDER BY k."StepHebrewWordId") FILTER (WHERE k."Status" = 'confirmed') AS "Confirmed"
                                           , array_agg(k."StepHebrewWordId" ORDER BY k."StepHebrewWordId") FILTER (WHERE k."Status" = 'proposed') AS "Proposed"
                                      FROM "unshackled-word"."LxxHebrewLinks" k
                                      WHERE k."LxxWordId" = w."Id"
                                  ) hl ON TRUE
                                  WHERE 1=1
                                      AND (COALESCE(rm."HebRefId", l."HebRefId") BETWEEN @FromHebRefId AND @ToHebRefId
                                           OR l."AfterHebRefId" BETWEEN @FromHebRefId AND @ToHebRefId)
                                  ORDER BY l."SortOrder", w."Position"
                                  """;

    /// <summary><see cref="Chapter"/> without tags, glosses and links (roadmap 0042).</summary>
    public const string Text = $"""
                                  {VerseIdsAndUnits}

                                  SELECT w."Id"
                                       , w."LxxVerseId"
                                       , w."Position"
                                       , w."Greek"
                                  FROM "unshackled-word"."LxxVerses" l
                                  LEFT JOIN LATERAL (SELECT MIN(m."HebRefId") AS "HebRefId"
                                                     FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                     WHERE m."LxxRefId" = l."LxxRefId") rm ON TRUE
                                  JOIN "unshackled-word"."LxxWords" w ON w."LxxVerseId" = l."Id"
                                  WHERE 1=1
                                      AND (COALESCE(rm."HebRefId", l."HebRefId") BETWEEN @FromHebRefId AND @ToHebRefId
                                           OR l."AfterHebRefId" BETWEEN @FromHebRefId AND @ToHebRefId)
                                  ORDER BY l."SortOrder", w."Position"
                                  """;


    /// <summary>One word with its unit and tag (any status). Parameter LxxWordId.</summary>
    public const string Word = """
                               SELECT w."Id"
                                    , w."LxxVerseId"
                                    , w."Position"
                                    , w."Greek"
                                    , t."Lemma"
                                    , t."Strongs"
                                    , t."Morphology"
                                    , t."Status"
                                    , t."Source"
                                    , l."BibleBookId"
                                    , l."TextForm"
                                    , l."Chapter"
                                    , l."Verse"
                                    , l."Subverse"
                                    , l."HebRefId"
                                    , l."AfterHebRefId"
                                    , l."MapKind"
                               FROM "unshackled-word"."LxxWords" w
                               JOIN "unshackled-word"."LxxVerses" l ON l."Id" = w."LxxVerseId"
                               LEFT JOIN "unshackled-word"."LxxWordTags" t ON t."LxxWordId" = w."Id"
                               WHERE 1=1
                                   AND w."Id" = @LxxWordId
                               """;
}
