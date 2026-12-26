using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Infrastructure.Speakers;

/// <summary>See <see cref="ISpeakerOpenRepository"/>. The static methods run on a given connection for the database tests.</summary>
public sealed class SpeakerOpenRepository : ISpeakerOpenRepository
{
    // The Elberfelder verse of a STEP verse, the reverse of the chapter queries (VerseMappingSql): the first reader verse that shows it.
    internal const string ReaderVerses = """
                                        reader AS (SELECT r."StepRef"
                                                        , min(r."ReaderRef") "HebRefId"
                                                   FROM (SELECT m."LxxRefId" "StepRef"
                                                              , m."HebRefId" "ReaderRef"
                                                         FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                             JOIN wanted x ON x."LxxRefId" = m."LxxRefId"
                                                         UNION ALL
                                                         SELECT x."LxxRefId"
                                                              , x."LxxRefId"
                                                         FROM wanted x
                                                         WHERE NOT EXISTS (SELECT 1
                                                                           FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                                           WHERE m."HebRefId" = x."LxxRefId")) r
                                                   WHERE EXISTS (SELECT 1
                                                                 FROM "unshackled-word"."Elb1871Words" ew
                                                                 WHERE ew."HebRefId" = r."ReaderRef")
                                                   GROUP BY r."StepRef")
                                        """;

    public const string OpenWords = $"""
                                     WITH open AS MATERIALIZED (SELECT s."LxxRefId"
                                                                     , s."Position"
                                                                     , s."Occurrence"
                                                                     , s."AltSpeakerIds"
                                                                FROM "unshackled-word"."SpeakerSourceWords" s
                                                                WHERE 1=1
                                                                    AND s."SpeakerId" IS NULL
                                                                    AND s."LxxRefId" >= @From AND s."LxxRefId" < @To
                                                                    AND NOT EXISTS (SELECT 1
                                                                                    FROM "unshackled-word"."SpeakerWordTags" t
                                                                                    WHERE 1=1
                                                                                        AND t."LxxRefId" = s."LxxRefId"
                                                                                        AND t."Position" = s."Position"
                                                                                        AND t."Occurrence" = s."Occurrence"
                                                                                        AND t."Status" = 'confirmed'))
                                        , wanted AS (SELECT DISTINCT o."LxxRefId" FROM open o)
                                        , {ReaderVerses}
                                     SELECT (r."HebRefId" / 1000000) "BibleBookId"
                                          , r."HebRefId"
                                          , o."AltSpeakerIds"
                                     FROM open o
                                         JOIN reader r ON r."StepRef" = o."LxxRefId"
                                     ORDER BY r."HebRefId", o."LxxRefId", o."Position", o."Occurrence"
                                     """;

    public const string Tags = $"""
                                WITH wanted AS (SELECT DISTINCT t."LxxRefId"
                                                FROM "unshackled-word"."SpeakerWordTags" t
                                                WHERE 1=1
                                                    AND t."Status" = 'confirmed'
                                                    AND t."LxxRefId" >= @From AND t."LxxRefId" < @To)
                                   , {ReaderVerses}
                                SELECT COALESCE(r."HebRefId", t."LxxRefId") "HebRefId"
                                     , t."Position"
                                     , t."Occurrence"::int4 "Occurrence"
                                     , t."SpeakerId"
                                     , t."WordHash"
                                     , t."UpdatedAt"
                                     , CASE WHEN t."LxxRefId" >= 40000000
                                           THEN (SELECT w."Greek"
                                                 FROM "unshackled-word"."StepGreekWords" w
                                                 WHERE w."LxxRefId" = t."LxxRefId" AND w."PositionInVerse" = t."Position"
                                                 ORDER BY w."Id"
                                                 OFFSET t."Occurrence" LIMIT 1)
                                           ELSE (SELECT w."Hebrew"
                                                 FROM "unshackled-word"."StepHebrewWords" w
                                                 WHERE w."LxxRefId" = t."LxxRefId" AND w."PositionInVerse" = t."Position"
                                                 ORDER BY w."Id"
                                                 OFFSET t."Occurrence" LIMIT 1)
                                           END "Text"
                                FROM "unshackled-word"."SpeakerWordTags" t
                                    LEFT JOIN reader r ON r."StepRef" = t."LxxRefId"
                                WHERE 1=1
                                    AND t."Status" = 'confirmed'
                                    AND t."LxxRefId" >= @From AND t."LxxRefId" < @To
                                ORDER BY 1, t."Position", t."Occurrence"
                                """;

    private readonly IDbConnectionFactory _factory;

    public SpeakerOpenRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<OpenSpeakerWordRow>> GetOpenWordsAsync(int? bibleBookId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<OpenSpeakerWordRow>(new CommandDefinition(OpenWords, BookRange(bibleBookId), cancellationToken: token))).AsList();
    }

    public async Task<IReadOnlyList<SpeakerTagCheckRow>> GetTagsAsync(int? bibleBookId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<SpeakerTagCheckRow>(new CommandDefinition(Tags, BookRange(bibleBookId), cancellationToken: token))).AsList();
    }

    public async Task<IReadOnlyList<SpeakerImportBookResponse>> GetReportAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT "BibleBookId", "SourceWords", "Aligned", "WithSpeaker", "Filled", "Open", "SpansKept", "SpansCorrected", "SpansOpened"
                           FROM "unshackled-word"."SpeakerImportBooks"
                           ORDER BY "BibleBookId"
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return (await connection.QueryAsync<SpeakerImportBookResponse>(new CommandDefinition(sql, cancellationToken: token))).AsList();
    }

    public static object BookRange(int? bibleBookId) => bibleBookId is { } book
        ? new { From = book * 1_000_000, To = (book + 1) * 1_000_000 }
        : new { From = 0, To = int.MaxValue };
}
