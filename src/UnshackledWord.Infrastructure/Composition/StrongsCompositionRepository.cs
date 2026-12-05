using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>
/// Dapper reads of <c>StrongsCompositionLinks</c> and <c>StrongsCompositionChecks</c> by key (roadmap 0034). Components join
/// <c>StepStrongsLexicon</c> through the unique generated <c>StrongsKey</c> (plan measured in 0034.1). The static methods take a reader so the
/// database tests can run them inside a rolled-back transaction.
/// </summary>
public sealed class StrongsCompositionRepository : IStrongsCompositionRepository
{
    private readonly IDbReader _dbReader;

    public StrongsCompositionRepository(IDbReader dbReader)
    {
        _dbReader = dbReader;
    }

    public Task<StrongsCompositionSet> GetConfirmedAsync(IReadOnlyCollection<string> keys, CancellationToken token = default) =>
        ReadConfirmedAsync(_dbReader, keys);

    public Task<StrongsCompositionEntry> GetEntryAsync(string key, CancellationToken token = default) =>
        ReadEntryAsync(_dbReader, key);

    public static async Task<StrongsCompositionSet> ReadConfirmedAsync(IDbReader dbReader, IReadOnlyCollection<string> keys)
    {
        if (keys.Count == 0)
        {
            return StrongsCompositionSet.Empty;
        }

        var parameters = new { Keys = keys.Distinct(StringComparer.Ordinal).ToArray(), Status = StrongsComposition.Confirmed };
        var parts = (await dbReader.ReadAsListAsync<StrongsCompositionPartRow>(StrongsCompositionSql.ConfirmedParts, parameters)).ToList();
        var checks = (await dbReader.ReadAsListAsync<StrongsCompositionCheckDbo>(StrongsCompositionSql.ChecksByKeys, parameters)).ToList();

        return new StrongsCompositionSet(parts, checks);
    }

    public static async Task<StrongsCompositionEntry> ReadEntryAsync(IDbReader dbReader, string key)
    {
        var links = (await dbReader.ReadAsListAsync<StrongsCompositionLinkDbo>(StrongsCompositionSql.LinksByKey, new { Key = key })).ToList();
        var checks = (await dbReader.ReadAsListAsync<StrongsCompositionCheckDbo>(StrongsCompositionSql.ChecksByKey, new { Key = key })).ToList();

        return new StrongsCompositionEntry(key, links, checks);
    }
}

/// <summary>The SQL of <see cref="StrongsCompositionRepository"/>.</summary>
public static class StrongsCompositionSql
{
    public const string ConfirmedParts = """
                                         SELECT l."ParentKey"
                                              , l."Position"
                                              , l."ComponentKey"
                                              , l."ComponentForm"
                                              , l."Kind"
                                              , l."Hedged"
                                              , l."Source"
                                              , x."OriginalWord"     AS "Lemma"
                                              , x."Transliteration"
                                              , x."Gloss"
                                         FROM "unshackled-word"."StrongsCompositionLinks" l
                                         LEFT JOIN "unshackled-word"."StepStrongsLexicon" x ON x."StrongsKey" = l."ComponentKey"
                                         WHERE 1=1
                                             AND l."ParentKey" = ANY(@Keys)
                                             AND l."Status" = @Status
                                         ORDER BY l."Position", l."ParentKey"
                                         """;

    public const string ChecksByKeys = """
                                       SELECT c."Key"
                                            , c."Status"
                                            , c."Outcome"
                                            , c."Source"
                                            , c."AgentRunId"
                                            , c."UserId"
                                            , c."Note"
                                            , c."UpdatedAt"
                                       FROM "unshackled-word"."StrongsCompositionChecks" c
                                       WHERE 1=1
                                           AND c."Key" = ANY(@Keys)
                                           AND c."Status" = @Status
                                       ORDER BY c."Key"
                                       """;

    public const string LinksByKey = """
                                     SELECT l."ParentKey"
                                          , l."Status"
                                          , l."Position"
                                          , l."ComponentKey"
                                          , l."ComponentForm"
                                          , l."Kind"
                                          , l."Hedged"
                                          , l."Source"
                                          , l."AgentRunId"
                                          , l."UserId"
                                          , l."UpdatedAt"
                                     FROM "unshackled-word"."StrongsCompositionLinks" l
                                     WHERE 1=1
                                         AND l."ParentKey" = @Key
                                     ORDER BY l."Status", l."Position"
                                     """;

    public const string ChecksByKey = """
                                      SELECT c."Key"
                                           , c."Status"
                                           , c."Outcome"
                                           , c."Source"
                                           , c."AgentRunId"
                                           , c."UserId"
                                           , c."Note"
                                           , c."UpdatedAt"
                                      FROM "unshackled-word"."StrongsCompositionChecks" c
                                      WHERE 1=1
                                          AND c."Key" = @Key
                                      ORDER BY c."Status"
                                      """;
}
