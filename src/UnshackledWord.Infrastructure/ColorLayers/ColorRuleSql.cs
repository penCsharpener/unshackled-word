namespace UnshackledWord.Infrastructure.ColorLayers;

/// <summary>The words the rules are resolved on (roadmap 0044.8). "Occurrence" numbers the STEP words sharing reference and position in id order, as in the tags.</summary>
public static class ColorRuleSql
{
    private const string HebrewStrongs = """COALESCE(NULLIF(w."RootDisambiguatedStrongsInstance", ''), w."DisambiguatedStrongs")""";

    private const string HebrewColumns = $"""
                                          w."Id" "StepWordId"
                                               , w."LxxRefId"
                                               , w."PositionInVerse" "Position"
                                               , o."Occurrence"
                                               , w."Hebrew" "Text"
                                               , {HebrewStrongs} "Strongs"
                                               , w."Grammar"
                                          """;

    private const string GreekColumns = """
                                        w."Id" "StepWordId"
                                             , w."LxxRefId"
                                             , w."PositionInVerse" "Position"
                                             , o."Occurrence"
                                             , w."Greek" "Text"
                                             , w."DisambiguatedStrongs" "Strongs"
                                             , w."Morphology" "Grammar"
                                        """;

    private const string HebrewOccurrence = """
                                            CROSS JOIN LATERAL (SELECT count(*)::int2 "Occurrence"
                                                                FROM "unshackled-word"."StepHebrewWords" e
                                                                WHERE 1=1
                                                                    AND e."LxxRefId" = w."LxxRefId"
                                                                    AND e."PositionInVerse" = w."PositionInVerse"
                                                                    AND e."Id" < w."Id") o
                                            """;

    private const string GreekOccurrence = """
                                           CROSS JOIN LATERAL (SELECT count(*)::int2 "Occurrence"
                                                               FROM "unshackled-word"."StepGreekWords" e
                                                               WHERE 1=1
                                                                   AND e."LxxRefId" = w."LxxRefId"
                                                                   AND e."PositionInVerse" = w."PositionInVerse"
                                                                   AND e."Id" < w."Id") o
                                           """;

    public const string HebrewById = $"""
                                      SELECT {HebrewColumns}
                                      FROM "unshackled-word"."StepHebrewWords" w
                                          {HebrewOccurrence}
                                      WHERE 1=1
                                          AND w."Id" = ANY(@Ids)
                                      """;

    public const string GreekById = $"""
                                     SELECT {GreekColumns}
                                     FROM "unshackled-word"."StepGreekWords" w
                                         {GreekOccurrence}
                                     WHERE 1=1
                                         AND w."Id" = ANY(@Ids)
                                     """;

    // the lowest reader verse mapping to the STEP verse
    private const string ReaderVerse = """
                                       COALESCE((SELECT min(c."HebRefId")
                                                 FROM "unshackled-word"."BibleVerseCountingMapping" c
                                                 WHERE 1=1
                                                     AND c."LxxRefId" = w."LxxRefId"), w."LxxRefId") "HebRefId"
                                       """;

    public const string HebrewByVerse = $"""
                                         SELECT {HebrewColumns}
                                              , {ReaderVerse}
                                         FROM "unshackled-word"."StepHebrewWords" w
                                             {HebrewOccurrence}
                                         WHERE 1=1
                                             AND w."LxxRefId" = ANY(@Ids)
                                         """;

    public const string GreekByVerse = $"""
                                        SELECT {GreekColumns}
                                             , {ReaderVerse}
                                        FROM "unshackled-word"."StepGreekWords" w
                                            {GreekOccurrence}
                                        WHERE 1=1
                                            AND w."LxxRefId" = ANY(@Ids)
                                        """;

    // each STEP verse belongs to the lowest reader verse mapping to it, as in the reader
    private const string HebrewVerses = """
                                        WITH step_verses AS (SELECT DISTINCT ON (COALESCE(m."LxxRefId", v."HebRefId")) COALESCE(m."LxxRefId", v."HebRefId") "StepRef"
                                                                  , v."HebRefId" "ReaderRef"
                                                             FROM "unshackled-word"."Elb1871Verses" v
                                                                 LEFT JOIN "unshackled-word"."BibleVerseCountingMapping" m ON m."HebRefId" = v."HebRefId"
                                                             WHERE 1=1
                                                                 AND v."HebRefId" < 40000000
                                                             ORDER BY COALESCE(m."LxxRefId", v."HebRefId"), v."HebRefId")
                                        """;

    private const string GreekVerses = """
                                       WITH step_verses AS (SELECT DISTINCT ON (COALESCE(m."LxxRefId", v."HebRefId")) COALESCE(m."LxxRefId", v."HebRefId") "StepRef"
                                                                 , v."HebRefId" "ReaderRef"
                                                            FROM "unshackled-word"."Elb1871Verses" v
                                                                LEFT JOIN "unshackled-word"."BibleVerseCountingMapping" m ON m."HebRefId" = v."HebRefId"
                                                            WHERE 1=1
                                                                AND v."HebRefId" >= 40000000
                                                            ORDER BY COALESCE(m."LxxRefId", v."HebRefId"), v."HebRefId")
                                       """;

    public const string HebrewCandidates = $"""
                                            {HebrewVerses}
                                            SELECT {HebrewColumns}
                                                 , sv."ReaderRef" "HebRefId"
                                            FROM step_verses sv
                                                JOIN "unshackled-word"."StepHebrewWords" w ON w."LxxRefId" = sv."StepRef"
                                                {HebrewOccurrence}
                                            WHERE 1=1
                                                AND ({HebrewStrongs} ~ @StrongsPattern OR w."Grammar" ~ @GrammarPattern)
                                            ORDER BY sv."ReaderRef", sv."StepRef", w."PositionInVerse", w."Id"
                                            """;

    public const string GreekCandidates = $"""
                                           {GreekVerses}
                                           SELECT {GreekColumns}
                                                , sv."ReaderRef" "HebRefId"
                                           FROM step_verses sv
                                               JOIN "unshackled-word"."StepGreekWords" w ON w."LxxRefId" = sv."StepRef"
                                               {GreekOccurrence}
                                           WHERE 1=1
                                               AND (w."DisambiguatedStrongs" ~ @StrongsPattern OR w."Morphology" ~ @GrammarPattern)
                                           ORDER BY sv."ReaderRef", sv."StepRef", w."PositionInVerse", w."Id"
                                           """;

    private const string LinkSelect = """
                                      SELECT ew."HebRefId"
                                           , ew."PositionInVerse" "Position"
                                           , m."StepWordId"
                                           , (EXISTS (SELECT 1
                                                      FROM "unshackled-word"."BibleVerseCountingMapping" c
                                                      WHERE 1=1
                                                          AND c."HebRefId" = ew."HebRefId"
                                                          AND c."LxxRefId" = s."LxxRefId")
                                               OR (s."LxxRefId" = ew."HebRefId" AND NOT EXISTS (SELECT 1
                                                                                                FROM "unshackled-word"."BibleVerseCountingMapping" c
                                                                                                WHERE 1=1
                                                                                                    AND c."HebRefId" = ew."HebRefId"))) "OwnVerse"
                                           , mo."Stts"
                                      """;

    private const string LinkJoins = """
                                     JOIN "unshackled-word"."Elb1871Words" ew ON ew."Id" = m."ElbWordId"
                                     LEFT JOIN "unshackled-word"."Elb1871Morphology" mo ON mo."HebRefId" = ew."HebRefId" AND mo."PositionInVerse" = ew."PositionInVerse"
                                     """;

    public const string HebrewLinks = $"""
                                       {LinkSelect}
                                       FROM "unshackled-word"."Elb1871HebrewMapping" m
                                           {LinkJoins}
                                           JOIN "unshackled-word"."StepHebrewWords" s ON s."Id" = m."StepWordId"
                                       WHERE 1=1
                                           AND m."ElbWordId" IN (SELECT h."ElbWordId"
                                                                 FROM "unshackled-word"."Elb1871HebrewMapping" h
                                                                 WHERE 1=1
                                                                     AND h."StepWordId" = ANY(@Ids)
                                                                     AND NOT COALESCE(h."IsAddedWord", FALSE))
                                           AND NOT COALESCE(m."IsAddedWord", FALSE)
                                       """;

    public const string GreekLinks = $"""
                                      {LinkSelect}
                                      FROM "unshackled-word"."Elb1871GreekMapping" m
                                          {LinkJoins}
                                          JOIN "unshackled-word"."StepGreekWords" s ON s."Id" = m."StepWordId"
                                      WHERE 1=1
                                          AND m."ElbWordId" IN (SELECT h."ElbWordId"
                                                                FROM "unshackled-word"."Elb1871GreekMapping" h
                                                                WHERE 1=1
                                                                    AND h."StepWordId" = ANY(@Ids)
                                                                    AND NOT COALESCE(h."IsAddedWord", FALSE))
                                          AND NOT COALESCE(m."IsAddedWord", FALSE)
                                      """;

    public const string GermanWords = """
                                      SELECT ew."HebRefId"
                                           , ew."PositionInVerse" "Position"
                                           , ew."WordInContext" "Text"
                                      FROM "unshackled-word"."Elb1871Words" ew
                                      WHERE 1=1
                                          AND ew."HebRefId" = ANY(@Ids)
                                      ORDER BY ew."HebRefId", ew."PositionInVerse"
                                      """;

    public const string Morphology = """
                                     SELECT mo."HebRefId"
                                          , mo."PositionInVerse" "Position"
                                          , mo."Stts"
                                     FROM "unshackled-word"."Elb1871Morphology" mo
                                     WHERE 1=1
                                         AND mo."HebRefId" BETWEEN @From AND @To
                                     """;
}
