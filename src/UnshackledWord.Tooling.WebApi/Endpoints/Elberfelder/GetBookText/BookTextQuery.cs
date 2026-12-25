using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Domain.WebApi.Elberfelder.GetBookText;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Elberfelder.GetBookText;

/// <summary>A word of a book: an Elb1871 word or, when IsRevised is set, a word of a revision variant.</summary>
public sealed class BookWordRow
{
    public int HebRefId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }
    public string WordInContext { get; set; } = default!;
    public bool IsRevised { get; set; }
    public int? BasePositionInVerse { get; set; }
}

/// <summary>
/// Reads the words of one book at a literalness level (roadmap 0040). Same text as <c>chapterWords</c>, but without the mapping joins:
/// there one word comes as several rows (one per original word) which the reader merges, here every word is one row.
/// </summary>
public static class BookTextQuery
{
    public static async Task<List<BookTextVerseResponse>> ReadAsync(IDbReader reader, int bibleBookId, int level)
    {
        var rows = level == RevisionSql.BaseOnlyLevel
            ? await reader.ReadAsListAsync<BookWordRow>(Base, new { BibleBookId = bibleBookId })
            : await reader.ReadAsListAsync<BookWordRow>(Revised, new
            {
                Level = level,
                FromRefId = RevisionSql.HebRefId(bibleBookId, 0, 0),
                ToRefId = RevisionSql.HebRefId(bibleBookId, 999, 999)
            });

        var verses = new List<BookTextVerseResponse>();
        BookTextVerseResponse? verse = null;
        foreach (var row in rows)
        {
            if (verse?.HebRefId != row.HebRefId)
            {
                verse = new BookTextVerseResponse
                {
                    HebRefId = row.HebRefId,
                    Chapter = row.Chapter,
                    Verse = row.Verse,
                    BasePositions = row.IsRevised ? [] : null
                };
                verses.Add(verse);
            }

            verse.Words.Add(row.WordInContext);
            verse.BasePositions?.Add(row.BasePositionInVerse);
        }

        return verses;
    }

    private const string Base = """
                                SELECT ew."HebRefId"
                                     , ew."Chapter"
                                     , ew."Verse"
                                     , ew."WordInContext"
                                FROM "unshackled-word"."Elb1871Words" ew
                                WHERE 1=1
                                    AND ew."BibleBookId" = @BibleBookId
                                ORDER BY ew."Chapter", ew."Verse", ew."PositionInVerse"
                                """;

    private const string Revised = $"""
                                    WITH ev AS ({RevisionSql.EffectiveVerses})
                                    SELECT ev."HebRefId"
                                         , ew."Chapter"
                                         , ew."Verse"
                                         , ew."PositionInVerse"
                                         , ew."WordInContext"
                                         , FALSE "IsRevised"
                                         , NULL::int4 "BasePositionInVerse"
                                    FROM ev
                                        JOIN "unshackled-word"."Elb1871Words" ew ON ew."HebRefId" = ev."HebRefId"
                                    WHERE ev."RevisionVerseId" IS NULL
                                    UNION ALL
                                    SELECT ev."HebRefId"
                                         , ev."HebRefId" / 1000 % 1000
                                         , ev."HebRefId" % 1000
                                         , rw."PositionInVerse"
                                         , rw."WordInContext"
                                         , TRUE
                                         , rw."BasePositionInVerse"
                                    FROM ev
                                        JOIN "unshackled-word"."RevisionWords" rw ON rw."RevisionVerseId" = ev."RevisionVerseId"
                                    ORDER BY "HebRefId", "PositionInVerse"
                                    """;
}
