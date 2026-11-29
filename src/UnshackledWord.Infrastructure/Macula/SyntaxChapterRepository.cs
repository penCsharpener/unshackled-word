using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Infrastructure.Macula;

/// <summary>
/// Dapper reads of the MACULA tokens of one chapter (roadmap 0033.5): the tokens of the STEP words of the chapter's Elberfelder verses, then every token
/// they name as head, referent or subject in a single <c>= ANY(@Ids)</c> query (targets may lie in any chapter or book).
/// </summary>
public sealed class SyntaxChapterRepository : ISyntaxChapterRepository
{
    private readonly IDbConnectionFactory _factory;

    public SyntaxChapterRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<SyntaxChapterRows> GetChapterAsync(bool hebrew, int fromHebRefId, int toHebRefId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var tokens = (await connection.QueryAsync<SyntaxTokenRow>(new CommandDefinition(
            hebrew ? SyntaxChapterSql.HebrewTokens : SyntaxChapterSql.GreekTokens,
            new { FromHebRefId = fromHebRefId, ToHebRefId = toHebRefId },
            cancellationToken: token))).ToList();

        if (tokens.Count == 0)
        {
            return new SyntaxChapterRows();
        }

        var ids = tokens
            .SelectMany(t => (t.ReferentIds ?? []).Concat(t.SubjectRefIds ?? []).Append(t.HeadId!))
            .Where(id => id is not null)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var targets = (await connection.QueryAsync<SyntaxTargetRow>(new CommandDefinition(
            hebrew ? SyntaxChapterSql.HebrewTargets : SyntaxChapterSql.GreekTargets,
            new { Ids = ids },
            cancellationToken: token))).ToList();

        return new SyntaxChapterRows { Tokens = tokens, Targets = targets };
    }
}

/// <summary>The SQL of <see cref="SyntaxChapterRepository"/>, public so the database tests can run it.</summary>
public static class SyntaxChapterSql
{
    public const string GreekTokens = """
                                      SELECT sw."Id" "StepWordId"
                                           , sw."LxxRefId"
                                           , sw."PositionInVerse" "Position"
                                           , t."Id" "TokenId"
                                           , NULL::int4 "MorphemeNo"
                                           , t."HeadId"
                                           , t."Relation"
                                           , t."HeadElided"
                                           , t."ReferentIds"
                                           , t."SubjectRefIds"
                                      FROM "unshackled-word"."StepGreekWords" sw
                                          JOIN "unshackled-word"."MaculaGreekTokens" t ON t."StepWordId" = sw."Id"
                                      WHERE 1=1
                                          AND sw."LxxRefId" IN (SELECT v."HebRefId"
                                                                FROM "unshackled-word"."Elb1871Verses" v
                                                                WHERE 1=1
                                                                    AND v."HebRefId" BETWEEN @FromHebRefId AND @ToHebRefId)
                                      ORDER BY sw."LxxRefId"
                                             , sw."PositionInVerse"
                                             , sw."Id"
                                             , t."Id"
                                      """;

    public const string HebrewTokens = """
                                       SELECT sw."Id" "StepWordId"
                                            , sw."LxxRefId"
                                            , sw."PositionInVerse" "Position"
                                            , t."Id" "TokenId"
                                            , t."MorphemeNo"::int4 "MorphemeNo"
                                            , t."HeadId"
                                            , t."Relation"
                                            , t."HeadElided"
                                            , t."ReferentIds"
                                            , t."SubjectRefIds"
                                       FROM "unshackled-word"."StepHebrewWords" sw
                                           JOIN "unshackled-word"."MaculaHebrewTokens" t ON t."StepWordId" = sw."Id"
                                       WHERE 1=1
                                           AND sw."LxxRefId" IN (SELECT v."HebRefId"
                                                                 FROM "unshackled-word"."Elb1871Verses" v
                                                                 WHERE 1=1
                                                                     AND v."HebRefId" BETWEEN @FromHebRefId AND @ToHebRefId)
                                       ORDER BY sw."LxxRefId"
                                              , sw."PositionInVerse"
                                              , sw."Id"
                                              , t."MorphemeNo"
                                              , t."Id"
                                       """;

    public const string GreekTargets = """
                                       SELECT t."Id" "TokenId"
                                            , t."BibleBookId"::int4 "BibleBookId"
                                            , t."Chapter"::int4 "Chapter"
                                            , t."Verse"::int4 "Verse"
                                            , t."Text"
                                            , sw."Id" "StepWordId"
                                            , sw."LxxRefId" "StepRefId"
                                            , sw."Greek" "StepText"
                                       FROM "unshackled-word"."MaculaGreekTokens" t
                                           LEFT JOIN "unshackled-word"."StepGreekWords" sw ON sw."Id" = t."StepWordId"
                                       WHERE 1=1
                                           AND t."Id" = ANY(@Ids)
                                       """;

    public const string HebrewTargets = """
                                        SELECT t."Id" "TokenId"
                                             , t."BibleBookId"::int4 "BibleBookId"
                                             , t."Chapter"::int4 "Chapter"
                                             , t."Verse"::int4 "Verse"
                                             , t."Text"
                                             , sw."Id" "StepWordId"
                                             , sw."LxxRefId" "StepRefId"
                                             , sw."Hebrew" "StepText"
                                        FROM "unshackled-word"."MaculaHebrewTokens" t
                                            LEFT JOIN "unshackled-word"."StepHebrewWords" sw ON sw."Id" = t."StepWordId"
                                        WHERE 1=1
                                            AND t."Id" = ANY(@Ids)
                                        """;
}
