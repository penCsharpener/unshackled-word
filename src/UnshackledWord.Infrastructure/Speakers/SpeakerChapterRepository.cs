using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Features.Speakers;

namespace UnshackledWord.Infrastructure.Speakers;

/// <summary>See <see cref="ISpeakerChapterRepository"/>.</summary>
public sealed class SpeakerChapterRepository : ISpeakerChapterRepository
{
    private readonly IDbConnectionFactory _factory;

    public SpeakerChapterRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<SpeakerGermanRow>> GetGermanRowsAsync(int bibleBookId, int chapter, int level, CancellationToken token = default)
    {
        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);
        var hebrew = RevisionSql.IsHebrew(bibleBookId);
        var sql = level == RevisionSql.BaseOnlyLevel
            ? hebrew ? SpeakerChapterSql.BaseHebrew : SpeakerChapterSql.BaseGreek
            : hebrew ? SpeakerChapterSql.RevisedHebrew : SpeakerChapterSql.RevisedGreek;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var (first, last) = await connection.QuerySingleAsync<(int First, int Last)>(new CommandDefinition(SpeakerChapterSql.NeighbourRange,
            new { BibleBookId = bibleBookId, From = from, To = to }, cancellationToken: token));
        var rows = await connection.QueryAsync<SpeakerGermanRow>(new CommandDefinition(sql,
            new { Level = level, FromRefId = first, ToRefId = last }, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<SpeakerStepValueRow>> GetStepValuesAsync(bool hebrew, IReadOnlyCollection<int> stepWordIds, CancellationToken token = default)
    {
        if (stepWordIds.Count == 0)
        {
            return [];
        }

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<SpeakerStepValueRow>(new CommandDefinition(hebrew ? SpeakerChapterSql.HebrewValues : SpeakerChapterSql.GreekValues,
            new { Ids = stepWordIds.ToArray() }, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<SpeakerRow>> GetSpeakersAsync(IReadOnlyCollection<int> ids, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<SpeakerRow>(new CommandDefinition(SpeakerChapterSql.Speakers, new { Ids = ids.ToArray() }, cancellationToken: token));
        return rows.AsList();
    }
}

/// <summary>The SQL of <see cref="SpeakerChapterRepository"/>.</summary>
public static class SpeakerChapterSql
{
    public const string NeighbourRange = """
                                         SELECT COALESCE((SELECT max(ew."HebRefId")
                                                          FROM "unshackled-word"."Elb1871Words" ew
                                                          WHERE 1=1
                                                              AND ew."BibleBookId" = @BibleBookId
                                                              AND ew."HebRefId" < @From), @From) "First"
                                              , COALESCE((SELECT min(ew."HebRefId")
                                                          FROM "unshackled-word"."Elb1871Words" ew
                                                          WHERE 1=1
                                                              AND ew."BibleBookId" = @BibleBookId
                                                              AND ew."HebRefId" > @To), @To) "Last"
                                         """;

    private const string GreekMapping = "\"unshackled-word\".\"Elb1871GreekMapping\"";
    private const string HebrewMapping = "\"unshackled-word\".\"Elb1871HebrewMapping\"";

    private const string BaseColumns = """
                                       SELECT ew."HebRefId"
                                            , ew."PositionInVerse" "Position"
                                            , ew."PositionInVerse" "BasePosition"
                                            , ew."WordInContext" "Text"
                                            , m."StepWordId"
                                            , COALESCE(m."IsAddedWord", FALSE) "IsAddedWord"
                                            , p."HebRefId" "ParentHebRefId"
                                            , p."PositionInVerse" "ParentPosition"
                                       """;

    private const string ParentJoin = """
                                      LEFT JOIN "unshackled-word"."Elb1871Words" p ON p."Id" = m."ParentGermanWordId"
                                      """;

    public const string BaseGreek = $"""
                                     {BaseColumns}
                                     FROM "unshackled-word"."Elb1871Words" ew
                                         LEFT JOIN {GreekMapping} m ON m."ElbWordId" = ew."Id"
                                         {ParentJoin}
                                     WHERE 1=1
                                         AND ew."HebRefId" BETWEEN @FromRefId AND @ToRefId
                                     ORDER BY ew."HebRefId", ew."PositionInVerse", m."Id"
                                     """;

    public const string BaseHebrew = $"""
                                      {BaseColumns}
                                      FROM "unshackled-word"."Elb1871Words" ew
                                          LEFT JOIN {HebrewMapping} m ON m."ElbWordId" = ew."Id"
                                          {ParentJoin}
                                      WHERE 1=1
                                          AND ew."HebRefId" BETWEEN @FromRefId AND @ToRefId
                                      ORDER BY ew."HebRefId", ew."PositionInVerse", m."Id"
                                      """;

    // verses without a variant show the base text and mapping, the others the words and mapping of the variant (as ChapterWordsQuery does)
    private const string RevisedUnion = """
                                        UNION ALL
                                        SELECT ev."HebRefId"
                                             , rw."PositionInVerse"
                                             , rw."BasePositionInVerse"
                                             , rw."WordInContext"
                                             , m."StepWordId"
                                             , COALESCE(m."IsAddedWord", FALSE)
                                             , prv."HebRefId"
                                             , prw."PositionInVerse"
                                        FROM ev
                                            JOIN "unshackled-word"."RevisionWords" rw ON rw."RevisionVerseId" = ev."RevisionVerseId"
                                            LEFT JOIN "unshackled-word"."RevisionMapping" m ON m."RevisionWordId" = rw."Id" AND m."Lang" =
                                        """;

    private const string RevisedTail = """
                                       LEFT JOIN "unshackled-word"."RevisionWords" prw ON prw."Id" = m."ParentRevisionWordId"
                                       LEFT JOIN "unshackled-word"."RevisionVerses" prv ON prv."Id" = prw."RevisionVerseId"
                                       ORDER BY "HebRefId", "Position"
                                       """;

    public const string RevisedGreek = $"""
                                        WITH ev AS ({RevisionSql.EffectiveVerses})
                                        {BaseColumns}
                                        FROM ev
                                            JOIN "unshackled-word"."Elb1871Words" ew ON ew."HebRefId" = ev."HebRefId"
                                            LEFT JOIN {GreekMapping} m ON m."ElbWordId" = ew."Id"
                                            {ParentJoin}
                                        WHERE ev."RevisionVerseId" IS NULL
                                        {RevisedUnion} 'G'
                                            {RevisedTail}
                                        """;

    public const string RevisedHebrew = $"""
                                         WITH ev AS ({RevisionSql.EffectiveVerses})
                                         {BaseColumns}
                                         FROM ev
                                             JOIN "unshackled-word"."Elb1871Words" ew ON ew."HebRefId" = ev."HebRefId"
                                             LEFT JOIN {HebrewMapping} m ON m."ElbWordId" = ew."Id"
                                             {ParentJoin}
                                         WHERE ev."RevisionVerseId" IS NULL
                                         {RevisedUnion} 'H'
                                             {RevisedTail}
                                         """;

    // "Occurrence" of SpeakerSourceWords and SpeakerWordTags numbers the STEP words sharing reference and position in id order (migrations 0082, 0083)
    public const string GreekValues = """
                                         SELECT w."Id" "StepWordId"
                                              , w."LxxRefId"
                                              , w."PositionInVerse" "Position"
                                              , w."Greek" "Text"
                                              , o."Occurrence"
                                              , s."SpeakerId"
                                              , s."AltSpeakerIds"
                                              , s."Origin"
                                              , t."LxxRefId" IS NOT NULL "HasTag"
                                              , t."SpeakerId" "TagSpeakerId"
                                              , t."WordHash" "TagWordHash"
                                              , t."Source" "TagSource"
                                         FROM "unshackled-word"."StepGreekWords" w
                                             CROSS JOIN LATERAL (SELECT count(*)::int2 "Occurrence"
                                                                 FROM "unshackled-word"."StepGreekWords" e
                                                                 WHERE 1=1
                                                                     AND e."LxxRefId" = w."LxxRefId"
                                                                     AND e."PositionInVerse" = w."PositionInVerse"
                                                                     AND e."Id" < w."Id") o
                                             LEFT JOIN "unshackled-word"."SpeakerSourceWords" s ON s."LxxRefId" = w."LxxRefId"
                                                 AND s."Position" = w."PositionInVerse"
                                                 AND s."Occurrence" = o."Occurrence"
                                             LEFT JOIN "unshackled-word"."SpeakerWordTags" t ON t."LxxRefId" = w."LxxRefId"
                                                 AND t."Position" = w."PositionInVerse"
                                                 AND t."Occurrence" = o."Occurrence"
                                                 AND t."Status" = 'confirmed'
                                         WHERE 1=1
                                             AND w."Id" = ANY(@Ids)
                                         """;

    public const string HebrewValues = """
                                          SELECT w."Id" "StepWordId"
                                               , w."LxxRefId"
                                               , w."PositionInVerse" "Position"
                                               , w."Hebrew" "Text"
                                               , o."Occurrence"
                                               , s."SpeakerId"
                                               , s."AltSpeakerIds"
                                               , s."Origin"
                                               , t."LxxRefId" IS NOT NULL "HasTag"
                                               , t."SpeakerId" "TagSpeakerId"
                                               , t."WordHash" "TagWordHash"
                                               , t."Source" "TagSource"
                                          FROM "unshackled-word"."StepHebrewWords" w
                                              CROSS JOIN LATERAL (SELECT count(*)::int2 "Occurrence"
                                                                  FROM "unshackled-word"."StepHebrewWords" e
                                                                  WHERE 1=1
                                                                      AND e."LxxRefId" = w."LxxRefId"
                                                                      AND e."PositionInVerse" = w."PositionInVerse"
                                                                      AND e."Id" < w."Id") o
                                              LEFT JOIN "unshackled-word"."SpeakerSourceWords" s ON s."LxxRefId" = w."LxxRefId"
                                                  AND s."Position" = w."PositionInVerse"
                                                  AND s."Occurrence" = o."Occurrence"
                                              LEFT JOIN "unshackled-word"."SpeakerWordTags" t ON t."LxxRefId" = w."LxxRefId"
                                                  AND t."Position" = w."PositionInVerse"
                                                  AND t."Occurrence" = o."Occurrence"
                                                  AND t."Status" = 'confirmed'
                                          WHERE 1=1
                                              AND w."Id" = ANY(@Ids)
                                          """;

    public const string Speakers = """
                                   SELECT "Id"
                                        , "Key"
                                        , "NameDe"
                                        , "NameEn"
                                        , "ColorRank"
                                   FROM "unshackled-word"."Speakers"
                                   WHERE "Id" = ANY(@Ids)
                                   """;
}
