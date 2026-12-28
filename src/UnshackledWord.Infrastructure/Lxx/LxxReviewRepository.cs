using System.Data;
using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AgentMapping.Lxx;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.Lxx.Review;

namespace UnshackledWord.Infrastructure.Lxx;

/// <summary>The LXX review page (roadmap 0028.7f): open work per chapter, the state of units, and the one transactional write path. SQL in <see cref="LxxReviewSql"/>.</summary>
public sealed class LxxReviewRepository : ILxxReviewRepository
{
    private readonly IDbConnectionFactory _factory;
    private readonly IGrammarFormsRefresher? _refresher;

    public LxxReviewRepository(IDbConnectionFactory factory, IGrammarFormsRefresher? refresher = null)
    {
        _factory = factory;
        _refresher = refresher;
    }

    public async Task<IReadOnlyList<LxxReviewChapterCountRow>> GetChapterCountsAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<LxxReviewChapterCountRow>(new CommandDefinition(LxxReviewSql.ChapterCounts, commandTimeout: 120, cancellationToken: token));

        return rows.ToList();
    }

    public async Task<IReadOnlyList<LxxCoverageRow>> GetCoverageAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<LxxCoverageRow>(new CommandDefinition(LxxReviewSql.Coverage, commandTimeout: 120, cancellationToken: token));

        return rows.ToList();
    }

    public async Task<LxxReviewState> GetChapterAsync(int bibleBookId, int chapter, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        var units = (await connection.QueryAsync<LxxAgentUnitRow>(new CommandDefinition(LxxReviewSql.ChapterUnits, new { BibleBookId = bibleBookId, Chapter = chapter }, cancellationToken: token))).ToList();

        return await ReadStateAsync(connection, null, units, token);
    }

    public async Task<LxxReviewApplied<T>> ApplyAsync<T>(IReadOnlyCollection<int> lxxVerseIds, Func<LxxReviewState, LxxReviewPlan<T>> plan, int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await ApplyAsync(connection, transaction, lxxVerseIds, plan, userId, token);
        if (result.Conflict)
        {
            transaction.Rollback();
        }
        else
        {
            transaction.Commit();
            if (_refresher is not null && result.TouchedStrongs is { Count: > 0 } touched)
            {
                // After the commit, so the refresh sees the new tags; it never throws (a failure leaves the Grammatik status stale).
                await _refresher.RefreshGreekGroupsAsync(touched, token);
            }
        }

        return result;
    }

    /// <summary>The write path inside a caller's transaction (the database tests roll it back). The caller commits unless <see cref="LxxReviewApplied{T}.Conflict"/>.</summary>
    public static async Task<LxxReviewApplied<T>> ApplyAsync<T>(IDbConnection connection, IDbTransaction transaction, IReadOnlyCollection<int> lxxVerseIds,
        Func<LxxReviewState, LxxReviewPlan<T>> plan, int userId, CancellationToken token = default)
    {
        var ids = lxxVerseIds.Distinct().Order().ToArray();
        // Lock the units first: two confirms of the same verse run one after the other, and the second sees the first one's result.
        await connection.ExecuteAsync(new CommandDefinition(LxxReviewSql.LockUnits, new { Ids = ids }, transaction, cancellationToken: token));
        var units = (await connection.QueryAsync<LxxAgentUnitRow>(new CommandDefinition(LxxAgentSql.UnitsById, new { Ids = ids }, transaction, cancellationToken: token))).ToList();
        var state = await ReadStateAsync(connection, transaction, units, token);

        var decided = plan(state);
        if (decided.Write is not { IsEmpty: false } write)
        {
            return new LxxReviewApplied<T>(decided.Result, false);
        }

        if (write.ProposalCloses.Count > 0)
        {
            var closed = await connection.ExecuteAsync(new CommandDefinition(LxxReviewSql.CloseProposals, new
            {
                Ids = write.ProposalCloses.Select(c => c.Id).ToArray(),
                Statuses = write.ProposalCloses.Select(c => c.Status).ToArray(),
                UserId = userId,
            }, transaction, cancellationToken: token));
            if (closed != write.ProposalCloses.Count)
            {
                return new LxxReviewApplied<T>(decided.Result, true);
            }
        }

        var touchedStrongs = new List<string>();
        if (write.Tags.Count > 0)
        {
            var wordIds = write.Tags.Select(t => t.LxxWordId).ToArray();
            touchedStrongs.AddRange(await connection.QueryAsync<string>(new CommandDefinition(LxxReviewSql.TagStrongsOf, new { Ids = wordIds }, transaction, cancellationToken: token)));
            touchedStrongs.AddRange(write.Tags.Select(t => t.Strongs));
            await connection.ExecuteAsync(new CommandDefinition(LxxReviewSql.UpsertConfirmedTags, new
            {
                Ids = write.Tags.Select(t => t.LxxWordId).ToArray(),
                Lemmas = write.Tags.Select(t => t.Lemma).ToArray(),
                Strongs = write.Tags.Select(t => t.Strongs).ToArray(),
                Morphologies = write.Tags.Select(t => t.Morphology).ToArray(),
                Sources = write.Tags.Select(t => t.Source).ToArray(),
                UserId = userId,
            }, transaction, cancellationToken: token));
        }

        if (write.LinkWordIds.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(LxxReviewSql.DeleteLinks, new { Ids = write.LinkWordIds.Distinct().ToArray() }, transaction, cancellationToken: token));
            var links = write.Links.Distinct().ToList();
            if (links.Count > 0)
            {
                await connection.ExecuteAsync(new CommandDefinition(LxxReviewSql.InsertConfirmedLinks, new
                {
                    WordIds = links.Select(l => l.LxxWordId).ToArray(),
                    HebrewIds = links.Select(l => l.StepHebrewWordId).ToArray(),
                    UserId = userId,
                }, transaction, cancellationToken: token));
            }
        }

        foreach (var audit in write.Audits)
        {
            await connection.ExecuteAsync(new CommandDefinition(LxxReviewSql.InsertAudit, new
            {
                audit.LxxVerseId,
                audit.Action,
                Before = audit.BeforeJson,
                After = audit.AfterJson,
                UserId = userId,
            }, transaction, cancellationToken: token));
        }

        return new LxxReviewApplied<T>(decided.Result, false, [.. touchedStrongs.Distinct(StringComparer.Ordinal)]);
    }

    private static async Task<LxxReviewState> ReadStateAsync(IDbConnection connection, IDbTransaction? transaction, List<LxxAgentUnitRow> units, CancellationToken token)
    {
        if (units.Count == 0)
        {
            return new LxxReviewState();
        }

        var unitIds = units.Select(u => u.Id).ToArray();
        var words = (await connection.QueryAsync<LxxAgentWordRow>(new CommandDefinition(LxxAgentSql.Words, new { Ids = unitIds }, transaction, cancellationToken: token))).ToList();
        var hebRefIds = units.Where(u => u.HebRefId is not null).Select(u => u.HebRefId!.Value).Distinct().ToArray();
        var hebrew = hebRefIds.Length == 0
            ? []
            : (await connection.QueryAsync<AgentSourceWordRow>(new CommandDefinition(LxxAgentSql.HebrewWords, new { HebRefIds = hebRefIds }, transaction, cancellationToken: token))).ToList();
        var links = (await connection.QueryAsync<LxxReviewLinkRow>(new CommandDefinition(LxxReviewSql.Links, new { Ids = words.Select(w => w.Id).ToArray() }, transaction, cancellationToken: token))).ToList();
        var proposals = (await connection.QueryAsync<LxxReviewProposalRow>(new CommandDefinition(LxxReviewSql.OpenProposals, new { Ids = unitIds }, transaction, cancellationToken: token))).ToList();

        var (german, germanIds, notes) = await ReadHebrewTipsAsync(connection, transaction, hebrew, token);
        var germanWords = hebRefIds.Length == 0
            ? []
            : (await connection.QueryAsync<LxxReviewGermanVerseWordRow>(new CommandDefinition(LxxReviewSql.GermanVerseWords, new { HebRefIds = hebRefIds }, transaction, cancellationToken: token))).ToList();

        return new LxxReviewState
        {
            Units = units,
            Words = words,
            HebrewWords = hebrew,
            Links = links,
            Proposals = proposals,
            HebrewGerman = german,
            HebrewGermanIds = germanIds,
            HebrewNotes = notes,
            GermanWords = germanWords,
        };
    }

    private static readonly Regex StrongsKey = new(@"^H0*(\d+)_?([A-Za-z]?)", RegexOptions.Compiled);
    private const int NoteLimit = 400;

    /// <summary>The hover tip data of the Hebrew words: mapped Elb1871 words and the shortened Strong's lexicon note.</summary>
    private static async Task<(Dictionary<int, string> German, Dictionary<int, IReadOnlyList<int>> GermanIds, Dictionary<int, string> Notes)> ReadHebrewTipsAsync(IDbConnection connection, IDbTransaction? transaction, List<AgentSourceWordRow> hebrew, CancellationToken token)
    {
        var german = new Dictionary<int, string>();
        var germanIds = new Dictionary<int, IReadOnlyList<int>>();
        var notes = new Dictionary<int, string>();
        if (hebrew.Count == 0)
        {
            return (german, germanIds, notes);
        }

        var ids = hebrew.Select(h => h.Id).ToArray();
        var rows = await connection.QueryAsync<LxxReviewGermanRow>(new CommandDefinition(LxxReviewSql.HebrewGerman, new { Ids = ids }, transaction, cancellationToken: token));
        foreach (var g in rows.GroupBy(r => r.HebrewWordId))
        {
            german[g.Key] = string.Join(" ", g.Select(r => r.Word));
            germanIds[g.Key] = [.. g.Select(r => r.ElbWordId)];
        }

        var keys = hebrew.Select(h => (Word: h, Match: h.Strongs is null ? null : StrongsKey.Match(h.Strongs))).Where(x => x.Match is { Success: true }).ToList();
        if (keys.Count == 0)
        {
            return (german, germanIds, notes);
        }

        var numbers = keys.Select(k => int.Parse(k.Match!.Groups[1].Value)).Distinct().ToArray();
        var lexicon = (await connection.QueryAsync<LxxReviewLexiconRow>(new CommandDefinition(LxxReviewSql.HebrewLexicon, new { Numbers = numbers }, transaction, cancellationToken: token))).ToList();
        foreach (var (word, match) in keys)
        {
            var number = int.Parse(match!.Groups[1].Value);
            var extra = match.Groups[2].Value;
            var entry = lexicon.Where(l => l.Number == number)
                .OrderBy(l => string.Equals(l.Extra, extra, StringComparison.Ordinal) ? 0 : string.IsNullOrEmpty(l.Extra) ? 1 : 2)
                .ThenBy(l => l.LanguageId)
                .FirstOrDefault();
            var text = PlainNote(entry?.Lexicon);
            if (text.Length > 0)
            {
                notes[word.Id] = text;
            }
        }

        return (german, germanIds, notes);
    }

    /// <summary>Lexicon HTML (<c>&lt;br&gt;</c>, <c>&lt;i&gt;</c>) as plain lines, shortened.</summary>
    public static string PlainNote(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = Regex.Replace(html, "<br\\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]+>", string.Empty)).Trim();
        return text.Length <= NoteLimit ? text : text[..NoteLimit].TrimEnd() + "…";
    }
}

/// <summary>The SQL of <see cref="LxxReviewRepository"/>; public for the database tests.</summary>
public static class LxxReviewSql
{
    /// <summary>The Elb1871 words mapped to STEP Hebrew words, in reading order.</summary>
    public const string HebrewGerman = """
                                       SELECT m."StepWordId" "HebrewWordId"
                                            , w."Id" "ElbWordId"
                                            , w."PlainWord" "Word"
                                       FROM "unshackled-word"."Elb1871HebrewMapping" m
                                           JOIN "unshackled-word"."Elb1871Words" w ON w."Id" = m."ElbWordId"
                                       WHERE 1=1
                                           AND m."StepWordId" = ANY(@Ids)
                                       ORDER BY m."StepWordId"
                                              , w."PositionInVerse"
                                              , w."Id"
                                       """;

    /// <summary>
    /// The Elb1871 verse of each unit's Hebrew verse, <c>HebRefId</c> = the unit's one (Hebrew counting), which Elberfelder does not follow everywhere. The unit's
    /// own number is kept when <c>BibleVerseCountingMapping</c> (no row = same number) leads from it to the unit's <c>LxxRefId</c>, or when most mapped words of
    /// the unit's Hebrew words stand in it (Ps 20:2, where that table is wrong). Otherwise the lowest Elb verse the table gives for <c>LxxRefId</c>.
    /// </summary>
    public const string GermanVerseWords = """
                                           WITH unit_verses AS (SELECT DISTINCT l."HebRefId"
                                                                     , l."LxxRefId"
                                                                FROM "unshackled-word"."LxxVerses" l
                                                                WHERE 1=1
                                                                    AND l."HebRefId" = ANY(@HebRefIds))
                                              , elb_verses AS (SELECT u."HebRefId"
                                                                    , CASE
                                                                          WHEN EXISTS (SELECT 1 FROM "unshackled-word"."Elb1871Words" e WHERE e."HebRefId" = u."HebRefId")
                                                                               AND (EXISTS (SELECT 1
                                                                                            FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                                                            WHERE m."HebRefId" = u."HebRefId" AND m."LxxRefId" = u."LxxRefId")
                                                                                    OR (u."HebRefId" = u."LxxRefId" AND own."HebRefId" IS NULL)
                                                                                    OR linked."HebRefId" = u."HebRefId")
                                                                              THEN u."HebRefId"
                                                                          ELSE COALESCE((SELECT min(m."HebRefId")
                                                                                         FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                                                         WHERE m."LxxRefId" = u."LxxRefId"
                                                                                             AND EXISTS (SELECT 1 FROM "unshackled-word"."Elb1871Words" e WHERE e."HebRefId" = m."HebRefId")),
                                                                                        CASE
                                                                                            WHEN NOT EXISTS (SELECT 1
                                                                                                             FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                                                                             WHERE m."HebRefId" = u."LxxRefId")
                                                                                                THEN u."LxxRefId"
                                                                                        END,
                                                                                        u."HebRefId")
                                                                      END "ElbRefId"
                                                               FROM unit_verses u
                                                                   LEFT JOIN LATERAL (SELECT m."HebRefId"
                                                                                      FROM "unshackled-word"."BibleVerseCountingMapping" m
                                                                                      WHERE m."HebRefId" = u."HebRefId"
                                                                                      LIMIT 1) own ON TRUE
                                                                   LEFT JOIN LATERAL (SELECT e."HebRefId"
                                                                                      FROM "unshackled-word"."StepHebrewWords" shw
                                                                                          JOIN "unshackled-word"."Elb1871HebrewMapping" ehm ON ehm."StepWordId" = shw."Id"
                                                                                          JOIN "unshackled-word"."Elb1871Words" e ON e."Id" = ehm."ElbWordId"
                                                                                      WHERE 1=1
                                                                                          AND shw."LxxRefId" = u."LxxRefId"
                                                                                          AND u."HebRefId" = COALESCE(shw."LxxRefId" / 1000000 * 1000000 + shw."AltChapter" * 1000 + shw."AltVerse", shw."LxxRefId")
                                                                                      GROUP BY e."HebRefId"
                                                                                      ORDER BY count(*) DESC
                                                                                             , e."HebRefId"
                                                                                      LIMIT 1) linked ON TRUE)
                                           SELECT w."Id"
                                                , v."HebRefId"
                                                , w."WordInContext" "Text"
                                           FROM elb_verses v
                                               JOIN "unshackled-word"."Elb1871Words" w ON w."HebRefId" = v."ElbRefId"
                                           ORDER BY v."HebRefId"
                                                  , w."PositionInVerse"
                                           """;


    /// <summary>Hebrew (0) and Aramaic (1) Strong's lexicon rows of the given numbers.</summary>
    public const string HebrewLexicon = """
                                        SELECT ssl."Number"
                                             , ssl."Extra"
                                             , ssl."LanguageId"
                                             , ssl."Lexicon"
                                        FROM "unshackled-word"."StepStrongsLexicon" ssl
                                        WHERE 1=1
                                            AND ssl."LanguageId" IN (0, 1)
                                            AND ssl."Number" = ANY(@Numbers)
                                        """;

    /// <summary>Per book and Rahlfs chapter: units with a proposed tag or an open AI proposal, units with an AI proposal, low-confidence AI words.</summary>
    public const string ChapterCounts = """
                                        WITH proposed AS (
                                            SELECT DISTINCT w."LxxVerseId"
                                            FROM "unshackled-word"."LxxWordTags" t
                                                JOIN "unshackled-word"."LxxWords" w ON w."Id" = t."LxxWordId"
                                            WHERE 1=1
                                                AND t."Status" = 'proposed'
                                        ), ai AS (
                                            SELECT (p."Flags" ->> 'lxxVerseId')::int4 AS "LxxVerseId"
                                                 , (SELECT count(*)
                                                    FROM jsonb_array_elements(COALESCE(p."Lemmas", '[]'::jsonb)) e
                                                    WHERE 1=1
                                                        AND e ->> 'confidence' = 'low')::int4 AS "Low"
                                            FROM "unshackled-word"."AgentVerseProposals" p
                                            WHERE 1=1
                                                AND p."Language" = 'lxx'
                                                AND p."Status" = 'open'
                                                AND jsonb_typeof(p."Flags") = 'object'
                                        )
                                        SELECT v."BibleBookId"
                                             , v."Chapter"
                                             , count(*)::int4 AS "OpenUnits"
                                             , count(ai."LxxVerseId")::int4 AS "AiUnits"
                                             , COALESCE(sum(ai."Low"), 0)::int4 AS "LowWords"
                                        FROM "unshackled-word"."LxxVerses" v
                                            LEFT JOIN proposed pr ON pr."LxxVerseId" = v."Id"
                                            LEFT JOIN ai ON ai."LxxVerseId" = v."Id"
                                        WHERE 1=1
                                            AND (pr."LxxVerseId" IS NOT NULL OR ai."LxxVerseId" IS NOT NULL)
                                        GROUP BY v."BibleBookId"
                                               , v."Chapter"
                                        ORDER BY v."BibleBookId"
                                               , v."Chapter"
                                        """;

    /// <summary>
    /// Per book and Rahlfs chapter: units with words, words, words with a confirmed tag, and AI-tagged words (not confirmed; named by an open LXX proposal's
    /// <c>Lemmas[].lxxWordId</c> or tagged with source <c>ai</c>). Units without a Rahlfs reference (absent in Swete) have no words and are left out.
    /// </summary>
    public const string Coverage = """
                                   WITH ai_words AS (
                                       SELECT DISTINCT (e ->> 'lxxWordId')::int4 AS "LxxWordId"
                                       FROM "unshackled-word"."AgentVerseProposals" p
                                           CROSS JOIN LATERAL jsonb_array_elements(p."Lemmas") e
                                       WHERE 1=1
                                           AND p."Language" = 'lxx'
                                           AND p."Status" = 'open'
                                           AND jsonb_typeof(p."Lemmas") = 'array'
                                   ), units AS (
                                       SELECT v."BibleBookId"
                                            , v."Chapter"
                                            , count(*) AS "Words"
                                            , count(*) FILTER (WHERE t."Status" IS DISTINCT FROM 'confirmed'
                                                                 AND (a."LxxWordId" IS NOT NULL OR t."Source" = 'ai')) AS "AiTagged"
                                            , count(*) FILTER (WHERE t."Status" = 'confirmed') AS "Confirmed"
                                       FROM "unshackled-word"."LxxVerses" v
                                           JOIN "unshackled-word"."LxxWords" w ON w."LxxVerseId" = v."Id"
                                           LEFT JOIN "unshackled-word"."LxxWordTags" t ON t."LxxWordId" = w."Id"
                                           LEFT JOIN ai_words a ON a."LxxWordId" = w."Id"
                                       WHERE 1=1
                                           AND v."RahlfsRefId" IS NOT NULL
                                       GROUP BY v."Id"
                                   )
                                   SELECT u."BibleBookId"
                                        , u."Chapter"
                                        , count(*)::int4 AS "Units"
                                        , sum(u."Words")::int4 AS "Words"
                                        , sum(u."AiTagged")::int4 AS "AiTagged"
                                        , sum(u."Confirmed")::int4 AS "Confirmed"
                                   FROM units u
                                   GROUP BY u."BibleBookId"
                                          , u."Chapter"
                                   ORDER BY u."BibleBookId"
                                          , u."Chapter"
                                   """;

    /// <summary>Every unit of a Rahlfs chapter (subverses, additions, both Daniel forms), Swete order; the columns of <see cref="LxxAgentUnitRow"/>.</summary>
    public const string ChapterUnits = """
                                       SELECT l."Id"
                                            , l."BibleBookId"
                                            , l."Chapter"
                                            , l."Verse"
                                            , l."Subverse"
                                            , l."TextForm"
                                            , l."HebRefId"
                                            , l."MapKind"
                                            , l."SortOrder"
                                       FROM "unshackled-word"."LxxVerses" l
                                       WHERE 1=1
                                           AND l."BibleBookId" = @BibleBookId
                                           AND l."Chapter" = @Chapter
                                       ORDER BY l."SortOrder"
                                       """;

    public const string LockUnits = """
                                    SELECT l."Id"
                                    FROM "unshackled-word"."LxxVerses" l
                                    WHERE 1=1
                                        AND l."Id" = ANY(@Ids)
                                    ORDER BY l."Id"
                                    FOR UPDATE
                                    """;

    public const string Links = """
                                SELECT k."LxxWordId"
                                     , k."StepHebrewWordId"
                                     , k."Status"
                                FROM "unshackled-word"."LxxHebrewLinks" k
                                WHERE 1=1
                                    AND k."LxxWordId" = ANY(@Ids)
                                ORDER BY k."LxxWordId"
                                       , k."StepHebrewWordId"
                                """;

    /// <summary>Open LXX proposals of the units (<c>Flags.lxxVerseId</c>, written by the LXX submit path).</summary>
    public const string OpenProposals = """
                                        SELECT p."Id"
                                             , p."RunId"
                                             , (p."Flags" ->> 'lxxVerseId')::int4 AS "LxxVerseId"
                                             , p."Lemmas"::text AS "LemmasJson"
                                             , p."Links"::text AS "LinksJson"
                                             , p."Flags"::text AS "FlagsJson"
                                             , p."Note"
                                             , p."CreatedAt"
                                        FROM "unshackled-word"."AgentVerseProposals" p
                                        WHERE 1=1
                                            AND p."Language" = 'lxx'
                                            AND p."Status" = 'open'
                                            AND jsonb_typeof(p."Flags") = 'object'
                                            AND (p."Flags" ->> 'lxxVerseId')::int4 = ANY(@Ids)
                                        ORDER BY p."Id"
                                        """;

    /// <summary>Parallel arrays Ids, Lemmas, Strongs, Morphologies, Sources; every row becomes confirmed with the reviewer as user.</summary>
    /// <summary>Parameter Ids (word ids). The Strong's numbers of the tags that exist before the upsert replaces them.</summary>
    public const string TagStrongsOf = """
                                       SELECT DISTINCT t."Strongs"
                                       FROM "unshackled-word"."LxxWordTags" t
                                       WHERE 1=1
                                           AND t."LxxWordId" = ANY(@Ids)
                                       """;

    public const string UpsertConfirmedTags = """
                                              INSERT INTO "unshackled-word"."LxxWordTags" ("LxxWordId", "Lemma", "Strongs", "Morphology", "Status", "Source", "UserId", "UpdatedAt")
                                              SELECT p."LxxWordId"
                                                   , p."Lemma"
                                                   , p."Strongs"
                                                   , p."Morphology"
                                                   , 'confirmed'
                                                   , p."Source"
                                                   , @UserId
                                                   , now()
                                              FROM unnest(@Ids, @Lemmas, @Strongs, @Morphologies, @Sources) AS p ("LxxWordId", "Lemma", "Strongs", "Morphology", "Source")
                                              ON CONFLICT ("LxxWordId") DO UPDATE
                                              SET "Lemma" = EXCLUDED."Lemma"
                                                , "Strongs" = EXCLUDED."Strongs"
                                                , "Morphology" = EXCLUDED."Morphology"
                                                , "Status" = 'confirmed'
                                                , "Source" = EXCLUDED."Source"
                                                , "UserId" = EXCLUDED."UserId"
                                                , "UpdatedAt" = now()
                                              """;

    public const string DeleteLinks = """
                                      DELETE FROM "unshackled-word"."LxxHebrewLinks" k
                                      WHERE 1=1
                                          AND k."LxxWordId" = ANY(@Ids)
                                      """;

    public const string InsertConfirmedLinks = """
                                               INSERT INTO "unshackled-word"."LxxHebrewLinks" ("LxxWordId", "StepHebrewWordId", "Status", "UserId", "UpdatedAt")
                                               SELECT p."LxxWordId"
                                                    , p."StepHebrewWordId"
                                                    , 'confirmed'
                                                    , @UserId
                                                    , now()
                                               FROM unnest(@WordIds, @HebrewIds) AS p ("LxxWordId", "StepHebrewWordId")
                                               """;

    public const string InsertAudit = """
                                      INSERT INTO "unshackled-word"."LxxTagAudit" ("LxxVerseId", "Action", "Before", "After", "UserId")
                                      VALUES (@LxxVerseId, @Action, CAST(@Before AS jsonb), CAST(@After AS jsonb), @UserId)
                                      """;

    /// <summary>Only open proposals are closed; the row count tells whether every one still was.</summary>
    public const string CloseProposals = """
                                         UPDATE "unshackled-word"."AgentVerseProposals" p
                                         SET "Status" = c."Status"
                                           , "ReviewedByUserId" = @UserId
                                           , "ReviewedAt" = now()
                                         FROM unnest(@Ids, @Statuses) AS c ("Id", "Status")
                                         WHERE 1=1
                                             AND p."Id" = c."Id"
                                             AND p."Status" = 'open'
                                         """;
}
