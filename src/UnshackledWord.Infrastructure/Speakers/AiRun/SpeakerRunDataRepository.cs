using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;

namespace UnshackledWord.Infrastructure.Speakers.AiRun;

/// <summary>See <see cref="ISpeakerRunDataRepository"/>. The SQL is public so the database tests can run it on a given connection.</summary>
public sealed class SpeakerRunDataRepository : ISpeakerRunDataRepository
{
    // as in 05a-ai-run.md "Selection"; the reader verses are those of the tab "Offen"
    public const string AskedWords = $"""
                                      WITH answered AS MATERIALIZED (SELECT w."lxxRefId" "LxxRefId"
                                                                          , w."position" "Position"
                                                                          , w."occurrence" "Occurrence"
                                                                     FROM "unshackled-word"."SpeakerRunItems" i
                                                                         CROSS JOIN LATERAL jsonb_to_recordset(i."Words") w("lxxRefId" int4, "position" int4, "occurrence" int2)
                                                                     WHERE i."State" IN ('pending', 'rejected') OR i."Kind" = 'unknown')
                                         , asked AS MATERIALIZED (SELECT s."LxxRefId"
                                                                       , s."Position"
                                                                       , s."Occurrence"
                                                                  FROM "unshackled-word"."SpeakerSourceWords" s
                                                                  WHERE 1=1
                                                                      AND (s."SpeakerId" IS NULL) = @Gaps
                                                                      AND (@Gaps OR cardinality(s."AltSpeakerIds") > 0)
                                                                      AND s."LxxRefId" >= @From AND s."LxxRefId" < @To
                                                                      AND NOT EXISTS (SELECT 1
                                                                                      FROM "unshackled-word"."SpeakerWordTags" t
                                                                                      WHERE 1=1
                                                                                          AND t."LxxRefId" = s."LxxRefId"
                                                                                          AND t."Position" = s."Position"
                                                                                          AND t."Occurrence" = s."Occurrence"
                                                                                          AND t."Status" = 'confirmed')
                                                                      AND (@AskAgain OR NOT EXISTS (SELECT 1
                                                                                                    FROM answered a
                                                                                                    WHERE 1=1
                                                                                                        AND a."LxxRefId" = s."LxxRefId"
                                                                                                        AND a."Position" = s."Position"
                                                                                                        AND a."Occurrence" = s."Occurrence")))
                                         , wanted AS (SELECT DISTINCT a."LxxRefId" FROM asked a)
                                         , {SpeakerOpenRepository.ReaderVerses}
                                      SELECT r."HebRefId"
                                           , a."LxxRefId"
                                           , a."Position"
                                           , a."Occurrence"
                                      FROM asked a
                                          JOIN reader r ON r."StepRef" = a."LxxRefId"
                                      ORDER BY r."HebRefId", a."LxxRefId", a."Position", a."Occurrence"
                                      """;

    public const string Verses = """
                                 SELECT DISTINCT ew."HebRefId"
                                 FROM "unshackled-word"."Elb1871Words" ew
                                 WHERE 1=1
                                     AND ew."BibleBookId" BETWEEN @From / 1000000 AND @To / 1000000
                                     AND ew."HebRefId" BETWEEN @From AND @To
                                 ORDER BY ew."HebRefId"
                                 """;

    public const string GermanWords = """
                                      SELECT ew."HebRefId"
                                           , ew."WordInContext" "Text"
                                      FROM "unshackled-word"."Elb1871Words" ew
                                      WHERE ew."HebRefId" = ANY(@HebRefIds)
                                      ORDER BY ew."HebRefId", ew."PositionInVerse", ew."Id"
                                      """;

    public const string AnsweredWords = """
                                        SELECT w."lxxRefId" "LxxRefId"
                                             , w."position" "Position"
                                             , w."occurrence" "Occurrence"
                                             , COALESCE(i."State" = 'pending', FALSE) "Pending"
                                        FROM "unshackled-word"."SpeakerRunItems" i
                                            CROSS JOIN LATERAL jsonb_to_recordset(i."Words") w("lxxRefId" int4, "position" int4, "occurrence" int2)
                                        WHERE 1=1
                                            AND (i."State" IN ('pending', 'rejected') OR i."Kind" = 'unknown')
                                            AND w."lxxRefId" = ANY(@LxxRefIds)
                                        """;

    public const string ChapterSpeakers = """
                                          SELECT "LxxRefId" / 1000 "StepChapter"
                                               , COALESCE(t."SpeakerId", s."SpeakerId") "SpeakerId"
                                               , count(*)::int4 "Words"
                                          FROM (SELECT "LxxRefId", "Position", "Occurrence", "SpeakerId"
                                                FROM "unshackled-word"."SpeakerSourceWords"
                                                WHERE "LxxRefId" >= @From AND "LxxRefId" < @To) s
                                              FULL JOIN (SELECT "LxxRefId", "Position", "Occurrence", "SpeakerId"
                                                         FROM "unshackled-word"."SpeakerWordTags"
                                                         WHERE "Status" = 'confirmed' AND "LxxRefId" >= @From AND "LxxRefId" < @To) t
                                                  USING ("LxxRefId", "Position", "Occurrence")
                                          WHERE CASE WHEN t."LxxRefId" IS NULL THEN s."SpeakerId" ELSE t."SpeakerId" END IS NOT NULL
                                          GROUP BY 1, 2
                                          """;

    public const string Speakers = """
                                   SELECT "Id"
                                        , "Key"
                                        , "NameDe"
                                        , "NameEn"
                                        , "ColorRank"
                                   FROM "unshackled-word"."Speakers"
                                   """;

    private readonly IDbConnectionFactory _factory;

    public SpeakerRunDataRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public Task<IReadOnlyList<SpeakerRunWordRow>> GetAskedWordsAsync(string selection, int? bibleBookId, bool askAgain, CancellationToken token = default)
    {
        if (selection is not (SpeakerRunSelections.Gaps or SpeakerRunSelections.Uncertain))
        {
            throw new ArgumentOutOfRangeException(nameof(selection), selection, "Only gaps and uncertain are selected by a query.");
        }

        var parameters = new DynamicParameters(SpeakerOpenRepository.BookRange(bibleBookId));
        parameters.Add("Gaps", selection == SpeakerRunSelections.Gaps);
        parameters.Add("AskAgain", askAgain);

        return QueryAsync<SpeakerRunWordRow>(AskedWords, parameters, token);
    }

    public Task<IReadOnlyList<int>> GetVersesAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default) =>
        QueryAsync<int>(Verses, new { From = fromHebRefId, To = toHebRefId }, token);

    public Task<IReadOnlyList<SpeakerRunGermanRow>> GetGermanWordsAsync(IReadOnlyCollection<int> hebRefIds, CancellationToken token = default) =>
        QueryAsync<SpeakerRunGermanRow>(GermanWords, new { HebRefIds = hebRefIds.ToArray() }, token);

    public Task<IReadOnlyList<SpeakerAnsweredWordRow>> GetAnsweredWordsAsync(IReadOnlyCollection<int> lxxRefIds, CancellationToken token = default) =>
        QueryAsync<SpeakerAnsweredWordRow>(AnsweredWords, new { LxxRefIds = lxxRefIds.ToArray() }, token);

    public Task<IReadOnlyList<SpeakerChapterCount>> GetChapterSpeakersAsync(int bibleBookId, CancellationToken token = default) =>
        QueryAsync<SpeakerChapterCount>(ChapterSpeakers, SpeakerOpenRepository.BookRange(bibleBookId), token);

    public Task<IReadOnlyList<SpeakerRow>> GetSpeakersAsync(CancellationToken token = default) => QueryAsync<SpeakerRow>(Speakers, null, token);

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return (await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: token))).AsList();
    }
}
