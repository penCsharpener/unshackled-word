using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;

namespace UnshackledWord.Infrastructure.GrammarForms;

/// <summary>
/// Dapper access for the forms rebuild (roadmap 0037.1, migration 0067). The rows of one language are replaced as a whole in one transaction:
/// DELETE of the groups (forms cascade), INSERT … SELECT FROM unnest(arrays) of the groups, then of the forms joined to their group by
/// <c>LemmaKey</c>, then the run row is finished before the commit.
/// </summary>
public sealed class GrammarFormsRepository : IGrammarFormsRepository
{
    /// <summary>
    /// First key of the session-level advisory lock that allows one forms rebuild at a time (second key <see cref="RebuildLockKey"/>). Class 370_001
    /// is reserved for roadmap 0037 (verse similarity uses 270_001, TSK curation 240_003).
    /// </summary>
    public const int LockClass = 370_001;

    public const int RebuildLockKey = 1;

    /// <summary>
    /// Second key of the transaction-level advisory lock that every writer of <c>LemmaForms</c> takes first (full replace, per-lemma refresh, refresh of the
    /// <c>added</c> rows): two writers of the same group (an LXX confirm and an added form of λύω) wait for each other instead of deadlocking on the group row.
    /// </summary>
    public const int WriteLockKey = 2;

    /// <summary>Rows per INSERT statement.</summary>
    public const int BatchSize = 50_000;

    /// <summary>First <c>LxxRefId</c> of the NT (Matthew 1:1).</summary>
    public const int FirstNtRefId = 40_001_001;

    /// <summary>Joins the array values of one row into one parameter (<c>Variants</c>, <c>Spellings</c>); split again by <c>string_to_array</c>.</summary>
    private const string ArraySeparator = "\u001F";

    private const int CommandTimeout = 600;

    internal const int CommandTimeoutSeconds = CommandTimeout;

    private readonly IDbConnectionFactory _factory;

    public GrammarFormsRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<bool> IsRebuildLockHeldAsync(CancellationToken token = default)
    {
        // pg_advisory_lock(int4, int4) shows as classid = key 1, objid = key 2, objsubid = 2, scoped to the current database.
        const string sql = """
                           SELECT EXISTS (SELECT 1
                                          FROM pg_locks l
                                          WHERE 1=1
                                              AND l.locktype = 'advisory'
                                              AND l.granted
                                              AND l.database = (SELECT d.oid FROM pg_database d WHERE d.datname = current_database())
                                              AND l.classid = @LockClass
                                              AND l.objid = @RebuildLockKey
                                              AND l.objsubid = 2)
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new { LockClass, RebuildLockKey }, cancellationToken: token));
    }

    public async Task<IReadOnlyList<GrammarFormsRunRow>> GetRecentRunsAsync(int take, CancellationToken token = default)
    {
        const string sql = """
                           SELECT r."Id", r."Scope", r."StartedAt", r."FinishedAt", r."Groups", r."Rows", r."Skipped", r."Error"
                           FROM "unshackled-word"."LemmaFormRebuilds" r
                           ORDER BY r."StartedAt" DESC, r."Id" DESC
                           LIMIT @Take
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<GrammarFormsRunRow>(new CommandDefinition(sql, new { Take = take }, cancellationToken: token));

        return rows.ToList();
    }

    public async Task<bool> IsLxxStaleAsync(CancellationToken token = default)
    {
        // Stale: an LXX tag changed after the newest successful run (any scope), or a per-lemma refresh failed after the newest successful full rebuild.
        const string sql = """
                           SELECT (SELECT max(t."UpdatedAt") FROM "unshackled-word"."LxxWordTags" t)
                                      > COALESCE((SELECT max(r."FinishedAt") FROM "unshackled-word"."LemmaFormRebuilds" r WHERE r."FinishedAt" IS NOT NULL AND r."Error" IS NULL),
                                                 '-infinity'::timestamptz)
                                  OR EXISTS (SELECT 1
                                             FROM "unshackled-word"."LemmaFormRebuilds" f
                                             WHERE 1=1
                                                 AND f."Scope" = 'lemma'
                                                 AND f."Error" IS NOT NULL
                                                 AND f."StartedAt" > COALESCE((SELECT max(a."FinishedAt")
                                                                               FROM "unshackled-word"."LemmaFormRebuilds" a
                                                                               WHERE a."Scope" = 'all' AND a."FinishedAt" IS NOT NULL AND a."Error" IS NULL),
                                                                              '-infinity'::timestamptz))
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await connection.ExecuteScalarAsync<bool?>(new CommandDefinition(sql, cancellationToken: token)) ?? false;
    }

    public async Task<GrammarFormsCounts> GetCountsAsync(CancellationToken token = default)
    {
        const string groupSql = """
                                SELECT COUNT(*)::int4
                                FROM "unshackled-word"."LemmaFormGroups" g
                                """;
        const string rowSql = """
                              SELECT f."Corpus", f."Status", COUNT(*)::int4 AS "Rows"
                              FROM "unshackled-word"."LemmaForms" f
                              GROUP BY f."Corpus", f."Status"
                              ORDER BY f."Corpus", f."Status"
                              """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var groups = await connection.ExecuteScalarAsync<int>(new CommandDefinition(groupSql, cancellationToken: token));
        var corpora = await connection.QueryAsync<GrammarFormsCorpusCount>(new CommandDefinition(rowSql, cancellationToken: token));

        return new GrammarFormsCounts(groups, corpora.ToList());
    }

    public async Task<IAsyncDisposable?> TryAcquireRebuildLockAsync(CancellationToken token = default)
    {
        var connection = await _factory.CreateDbConnectionAsync(token);
        try
        {
            const string sql = """
                               SELECT pg_try_advisory_lock(@LockClass, @RebuildLockKey)
                               """;

            var acquired = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new { LockClass, RebuildLockKey }, cancellationToken: token));
            if (acquired)
            {
                return new RebuildLock(connection);
            }
        }
        catch
        {
            connection.Dispose();
            throw;
        }

        connection.Dispose();
        return null;
    }

    public async Task<int> FailInterruptedRunsAsync(CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."LemmaFormRebuilds" r
                           SET "FinishedAt" = clock_timestamp()
                             , "Error" = 'interrupted: still running when the next rebuild started'
                           WHERE 1=1
                               AND r."FinishedAt" IS NULL
                               AND r."Error" IS NULL
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
    }

    public async Task<int> CreateRunAsync(string scope, string? lemmaKey, CancellationToken token = default)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."LemmaFormRebuilds" ("Scope", "LemmaKey", "StartedAt")
                           VALUES (@Scope, @LemmaKey, now())
                           RETURNING "Id"
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, new { Scope = scope, LemmaKey = lemmaKey }, cancellationToken: token));
    }

    public async Task<IReadOnlyList<GreekWordFormSource>> GetGreekNtFormsAsync(IReadOnlyCollection<string>? strongs = null, CancellationToken token = default)
    {
        var filter = strongs is null ? string.Empty : "AND w.\"DisambiguatedStrongs\" = ANY(@Strongs)";
        var sql = $"""
                   SELECT w."DisambiguatedStrongs" AS "Strongs"
                        , w."Lemma"                AS "Lemma"
                        , w."LemmaNoDiacritics"    AS "LemmaNoDiacritics"
                        , w."Morphology"           AS "Code"
                        , w."Greek"                AS "Greek"
                        , count(*)::int4           AS "Occurrences"
                        , 'nt'::text               AS "Corpus"
                        , 'confirmed'::text        AS "Status"
                   FROM "unshackled-word"."StepGreekWords" w
                   WHERE 1=1
                       AND w."LxxRefId" >= @FirstNtRefId
                       AND w."Morphology" <> ''
                       {filter}
                   GROUP BY w."DisambiguatedStrongs", w."Lemma", w."LemmaNoDiacritics", w."Morphology", w."Greek"
                   """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<GreekWordFormSource>(new CommandDefinition(sql, new { FirstNtRefId, Strongs = strongs?.ToArray() },
            commandTimeout: CommandTimeout, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<GreekWordFormSource>> GetGreekLxxFormsAsync(IReadOnlyCollection<string>? strongs = null, CancellationToken token = default)
    {
        var filter = strongs is null ? string.Empty : "AND t.\"Strongs\" = ANY(@Strongs)";
        var sql = $"""
                   SELECT t."Strongs"      AS "Strongs"
                        , t."Lemma"        AS "Lemma"
                        , ''::text         AS "LemmaNoDiacritics"
                        , t."Morphology"   AS "Code"
                        , w."Greek"        AS "Greek"
                        , count(*)::int4   AS "Occurrences"
                        , 'lxx'::text      AS "Corpus"
                        , t."Status"       AS "Status"
                   FROM "unshackled-word"."LxxWordTags" t
                       JOIN "unshackled-word"."LxxWords" w ON w."Id" = t."LxxWordId"
                   WHERE 1=1
                       AND t."Morphology" <> ''
                       AND t."Status" IN ('confirmed', 'proposed')
                       {filter}
                   GROUP BY t."Strongs", t."Lemma", t."Morphology", w."Greek", t."Status"
                   """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = (await connection.QueryAsync<GreekWordFormSource>(new CommandDefinition(sql, new { Strongs = strongs?.ToArray() },
            commandTimeout: CommandTimeout, cancellationToken: token))).AsList();

        // The tags carry no lemma without diacritics; the NT words do (STEP's field), so an LXX-only lemma gets it computed the same way.
        return [.. rows.Select(r => r with { LemmaNoDiacritics = GreekFormsBuilder.StripDiacritics(r.Lemma) })];
    }

    public async Task<IReadOnlyList<LemmaLexiconEntry>> GetGreekLexiconAsync(IReadOnlyCollection<string>? strongs = null, CancellationToken token = default)
    {
        var ntFilter = strongs is null ? string.Empty : "AND w.\"DisambiguatedStrongs\" = ANY(@Strongs)";
        var lxxFilter = strongs is null ? string.Empty : "AND t.\"Strongs\" = ANY(@Strongs)";
        var sql = $"""
                   WITH word_strongs AS (
                       SELECT w."DisambiguatedStrongs"                     AS "Strongs"
                            , mode() WITHIN GROUP (ORDER BY w."Gloss")    AS "WordGloss"
                       FROM "unshackled-word"."StepGreekWords" w
                       WHERE 1=1
                           AND w."LxxRefId" >= @FirstNtRefId
                           {ntFilter}
                       GROUP BY w."DisambiguatedStrongs"
                       UNION ALL
                       SELECT DISTINCT t."Strongs"
                            , NULL::text
                       FROM "unshackled-word"."LxxWordTags" t
                       WHERE 1=1
                           AND t."Morphology" <> ''
                           {lxxFilter}
                           AND NOT EXISTS (SELECT 1
                                           FROM "unshackled-word"."StepGreekWords" nt
                                           WHERE nt."DisambiguatedStrongs" = t."Strongs"
                                               AND nt."LxxRefId" >= @FirstNtRefId)
                   )
                   SELECT ws."Strongs"                                                   AS "Strongs"
                        , COALESCE(l."Transliteration", '')                              AS "Transliteration"
                        , COALESCE(NULLIF(btrim(l."Gloss"), ''), btrim(ws."WordGloss"), '') AS "Gloss"
                   FROM word_strongs ws
                       LEFT JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = ws."Strongs"
                   """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<LemmaLexiconEntry>(new CommandDefinition(sql, new { FirstNtRefId, Strongs = strongs?.ToArray() },
            commandTimeout: CommandTimeout, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<HebrewWordFormSource>> GetHebrewFormsAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT w."DisambiguatedStrongs" AS "DisambiguatedStrongs"
                                , w."Grammar"              AS "Grammar"
                                , w."HebrewNormalised"     AS "HebrewNormalised"
                                , count(*)::int4           AS "Occurrences"
                           FROM "unshackled-word"."StepHebrewWords" w
                           WHERE 1=1
                               AND w."Grammar" <> ''
                               AND w."DisambiguatedStrongs" <> ''
                           GROUP BY w."DisambiguatedStrongs", w."Grammar", w."HebrewNormalised"
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<HebrewWordFormSource>(new CommandDefinition(sql, commandTimeout: CommandTimeout, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<HebrewLexiconEntry>> GetHebrewLexiconAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT l."StrongsKey"                           AS "Strongs"
                                , l."OriginalWord"                         AS "Lemma"
                                , l."OriginalWordNoDiacritics"             AS "LemmaNoDiacritics"
                                , COALESCE(l."Transliteration", '')        AS "Transliteration"
                                , COALESCE(btrim(l."Gloss"), '')           AS "Gloss"
                           FROM "unshackled-word"."StepStrongsLexicon" l
                           WHERE 1=1
                               AND l."StrongsKey" LIKE 'H%'
                               AND COALESCE(btrim(l."OriginalWord"), '') <> ''
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<HebrewLexiconEntry>(new CommandDefinition(sql, commandTimeout: CommandTimeout, cancellationToken: token));
        return rows.AsList();
    }

    public async Task ReplaceAsync(int runId, IReadOnlyCollection<string> languages, GrammarFormsBuild build, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await ReplaceAsync(connection, transaction, languages, build, token);

        // clock_timestamp(), not now(): inside the transaction now() is the time the replace began.
        const string finished = """
                                UPDATE "unshackled-word"."LemmaFormRebuilds" r
                                SET "FinishedAt" = clock_timestamp()
                                  , "Groups" = @Groups
                                  , "Rows" = @Rows
                                  , "Skipped" = @Skipped
                                  , "Error" = NULL
                                WHERE 1=1
                                    AND r."Id" = @RunId
                                """;

        await connection.ExecuteAsync(new CommandDefinition(finished,
            new { Groups = build.Groups.Count, Rows = build.Forms.Count, Skipped = build.SkippedWords, RunId = runId }, transaction, cancellationToken: token));

        transaction.Commit();
    }

    /// <summary>Waits for the <see cref="WriteLockKey"/> lock; it is released with the transaction. Re-entrant within one transaction.</summary>
    public static Task LockFormWritesAsync(IDbConnection connection, IDbTransaction transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT pg_advisory_xact_lock(@LockClass, @WriteLockKey)
                           """;

        return connection.ExecuteAsync(new CommandDefinition(sql, new { LockClass, WriteLockKey }, transaction, CommandTimeout, cancellationToken: token));
    }

    /// <summary>DELETE + batched unnest inserts on a given connection and transaction (public for a database test that rolls back).</summary>
    public static async Task ReplaceAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyCollection<string> languages, GrammarFormsBuild build,
        CancellationToken token = default)
    {
        const string delete = """
                              DELETE FROM "unshackled-word"."LemmaFormGroups" g
                              WHERE 1=1
                                  AND g."Language" = ANY(@Languages)
                              """;

        await LockFormWritesAsync(connection, transaction, token);
        await connection.ExecuteAsync(new CommandDefinition(delete, new { Languages = languages.ToArray() }, transaction, CommandTimeout, cancellationToken: token));

        await InsertAsync(connection, transaction, build, token);

        // All groups, not only these languages: vocab meanings change without a rebuild, so every full rebuild catches up.
        await RefreshGlossDeAsync(connection, transaction, null, token);
    }

    public async Task ReplaceGreekGroupsAsync(int runId, IReadOnlyCollection<string> baseStrongs, GrammarFormsBuild build, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await ReplaceGreekGroupsAsync(connection, transaction, baseStrongs, build, token);

        const string finished = """
                                UPDATE "unshackled-word"."LemmaFormRebuilds" r
                                SET "FinishedAt" = clock_timestamp()
                                  , "Groups" = @Groups
                                  , "Rows" = @Rows
                                  , "Skipped" = @Skipped
                                  , "Error" = NULL
                                WHERE 1=1
                                    AND r."Id" = @RunId
                                """;

        await connection.ExecuteAsync(new CommandDefinition(finished,
            new { Groups = build.Groups.Count, Rows = build.Forms.Count, Skipped = build.SkippedWords, RunId = runId }, transaction, cancellationToken: token));

        transaction.Commit();
    }

    /// <summary>Per-lemma refresh (0037.6): deletes the Greek groups of these base numbers (forms cascade) and inserts <paramref name="build"/> (public for a database test that rolls back).</summary>
    public static async Task ReplaceGreekGroupsAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyCollection<string> baseStrongs, GrammarFormsBuild build,
        CancellationToken token = default)
    {
        const string delete = """
                              DELETE FROM "unshackled-word"."LemmaFormGroups" g
                              WHERE 1=1
                                  AND g."Language" = 'grc'
                                  AND g."BaseStrongs" = ANY(@BaseStrongs)
                              """;

        await LockFormWritesAsync(connection, transaction, token);
        await connection.ExecuteAsync(new CommandDefinition(delete, new { BaseStrongs = baseStrongs.ToArray() }, transaction, CommandTimeout, cancellationToken: token));

        await InsertAsync(connection, transaction, build, token);
        await RefreshGlossDeAsync(connection, transaction, baseStrongs.ToArray(), token);
    }

    /// <summary>
    /// Sets "GlossDe" (migration 0070) to the first accepted VocabMeanings row (lowest Rank) of each group's base Strong's number;
    /// <paramref name="baseStrongs"/> null refreshes every group. Rows whose gloss did not change are not rewritten.
    /// </summary>
    public static Task RefreshGlossDeAsync(IDbConnection connection, IDbTransaction transaction, string[]? baseStrongs, CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."LemmaFormGroups" g
                           SET "GlossDe" = x."GlossDe"
                           FROM (
                                    SELECT g2."Id"
                                         , (
                                               SELECT m."German"
                                               FROM "unshackled-word"."VocabStrongs" vs
                                                   JOIN "unshackled-word"."VocabMeanings" m ON m."VocabEntryId" = vs."VocabEntryId"
                                               WHERE 1=1
                                                   AND vs."StrongsKey" = g2."BaseStrongs"
                                                   AND m."IsAccepted"
                                               ORDER BY m."Rank", m."Id"
                                               LIMIT 1
                                           ) AS "GlossDe"
                                    FROM "unshackled-word"."LemmaFormGroups" g2
                                    WHERE 1=1
                                        AND (@BaseStrongs::text[] IS NULL OR g2."BaseStrongs" = ANY(@BaseStrongs))
                                ) x
                           WHERE 1=1
                               AND g."Id" = x."Id"
                               AND g."GlossDe" IS DISTINCT FROM x."GlossDe"
                           """;

        return connection.ExecuteAsync(new CommandDefinition(sql, new { BaseStrongs = baseStrongs }, transaction, CommandTimeout, cancellationToken: token));
    }

    private static async Task InsertAsync(IDbConnection connection, IDbTransaction transaction, GrammarFormsBuild build, CancellationToken token)
    {
        const string insertGroups = """
                                    INSERT INTO "unshackled-word"."LemmaFormGroups" ("Language", "LemmaKey", "BaseStrongs", "Lemma", "LemmaNoDiacritics", "Transliteration", "Gloss",
                                                                                     "PartOfSpeech", "Variants", "CountNt", "CountOt", "CountLxxConfirmed", "CountLxxProposed")
                                    SELECT u."Language"
                                         , u."LemmaKey"
                                         , u."BaseStrongs"
                                         , u."Lemma"
                                         , u."LemmaNoDiacritics"
                                         , u."Transliteration"
                                         , u."Gloss"
                                         , u."PartOfSpeech"
                                         , string_to_array(u."Variants", @Separator)
                                         , u."CountNt"
                                         , u."CountOt"
                                         , u."CountLxxConfirmed"
                                         , u."CountLxxProposed"
                                    FROM unnest(@Languages::text[], @LemmaKeys::text[], @BaseStrongs::text[], @Lemmas::text[], @NoDiacritics::text[], @Transliterations::text[], @Glosses::text[],
                                                @PartsOfSpeech::text[], @Variants::text[], @CountNt::int4[], @CountOt::int4[], @CountLxxConfirmed::int4[], @CountLxxProposed::int4[])
                                        AS u ("Language", "LemmaKey", "BaseStrongs", "Lemma", "LemmaNoDiacritics", "Transliteration", "Gloss",
                                              "PartOfSpeech", "Variants", "CountNt", "CountOt", "CountLxxConfirmed", "CountLxxProposed")
                                    """;

        foreach (var batch in build.Groups.Chunk(BatchSize))
        {
            token.ThrowIfCancellationRequested();

            await connection.ExecuteAsync(new CommandDefinition(insertGroups, new
            {
                Separator = ArraySeparator,
                Languages = batch.Select(g => g.Language).ToArray(),
                LemmaKeys = batch.Select(g => g.LemmaKey).ToArray(),
                BaseStrongs = batch.Select(g => g.BaseStrongs).ToArray(),
                Lemmas = batch.Select(g => g.Lemma).ToArray(),
                NoDiacritics = batch.Select(g => g.LemmaNoDiacritics).ToArray(),
                Transliterations = batch.Select(g => g.Transliteration).ToArray(),
                Glosses = batch.Select(g => g.Gloss).ToArray(),
                PartsOfSpeech = batch.Select(g => g.PartOfSpeech).ToArray(),
                Variants = batch.Select(g => string.Join(ArraySeparator, g.Variants)).ToArray(),
                CountNt = batch.Select(g => g.CountNt).ToArray(),
                CountOt = batch.Select(g => g.CountOt).ToArray(),
                CountLxxConfirmed = batch.Select(g => g.CountLxxConfirmed).ToArray(),
                CountLxxProposed = batch.Select(g => g.CountLxxProposed).ToArray(),
            }, transaction, CommandTimeout, cancellationToken: token));
        }

        var inserted = await InsertFormsAsync(connection, transaction, build.Forms, token);

        // Every form must find its group; a mismatch would silently drop rows.
        if (inserted != build.Forms.Count)
        {
            throw new InvalidOperationException($"Inserted {inserted} of {build.Forms.Count} forms: some forms have no group");
        }

        // Added forms (0037.6b) are content: every replace copies them into the new groups as Corpus = added.
        await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, build.Groups.Select(g => g.LemmaKey).ToList(), token);
    }

    /// <summary>Batched unnest insert of <c>LemmaForms</c> rows joined to their group by <c>LemmaKey</c>; returns the rows written (a row without group is dropped).</summary>
    internal static async Task<int> InsertFormsAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyCollection<LemmaFormRow> forms, CancellationToken token)
    {
        const string insertForms = """
                                   INSERT INTO "unshackled-word"."LemmaForms" ("GroupId", "Strongs", "Corpus", "Status", "Code", "ParadigmGroup", "Tense", "Voice", "Mood",
                                                                               "Person", "Number", "Gender", "Case", "Degree", "Stem", "HebrewForm", "State", "Suffix",
                                                                               "Form", "FormKey", "Spellings", "Occurrences")
                                   SELECT g."Id"
                                        , u."Strongs"
                                        , u."Corpus"
                                        , u."Status"
                                        , u."Code"
                                        , u."ParadigmGroup"
                                        , u."Tense"
                                        , u."Voice"
                                        , u."Mood"
                                        , u."Person"
                                        , u."Number"
                                        , u."Gender"
                                        , u."Case"
                                        , u."Degree"
                                        , u."Stem"
                                        , u."HebrewForm"
                                        , u."State"
                                        , u."Suffix"
                                        , u."Form"
                                        , u."FormKey"
                                        , string_to_array(u."Spellings", @Separator)
                                        , u."Occurrences"
                                   FROM unnest(@LemmaKeys::text[], @Strongs::text[], @Corpora::text[], @Statuses::text[], @Codes::text[], @ParadigmGroups::text[],
                                               @Tenses::text[], @Voices::text[], @Moods::text[], @Persons::text[], @Numbers::text[], @Genders::text[], @Cases::text[],
                                               @Degrees::text[], @Stems::text[], @HebrewForms::text[], @States::text[], @Suffixes::text[],
                                               @Forms::text[], @FormKeys::text[], @Spellings::text[], @Occurrences::int4[])
                                       AS u ("LemmaKey", "Strongs", "Corpus", "Status", "Code", "ParadigmGroup",
                                             "Tense", "Voice", "Mood", "Person", "Number", "Gender", "Case",
                                             "Degree", "Stem", "HebrewForm", "State", "Suffix",
                                             "Form", "FormKey", "Spellings", "Occurrences")
                                       JOIN "unshackled-word"."LemmaFormGroups" g ON g."LemmaKey" = u."LemmaKey"
                                   """;

        var inserted = 0;
        foreach (var batch in forms.Chunk(BatchSize))
        {
            token.ThrowIfCancellationRequested();

            inserted += await connection.ExecuteAsync(new CommandDefinition(insertForms, new
            {
                Separator = ArraySeparator,
                LemmaKeys = batch.Select(f => f.LemmaKey).ToArray(),
                Strongs = batch.Select(f => f.Strongs).ToArray(),
                Corpora = batch.Select(f => f.Corpus).ToArray(),
                Statuses = batch.Select(f => f.Status).ToArray(),
                Codes = batch.Select(f => f.Code).ToArray(),
                ParadigmGroups = batch.Select(f => f.ParadigmGroup).ToArray(),
                Tenses = batch.Select(f => f.Keys.Tense).ToArray(),
                Voices = batch.Select(f => f.Keys.Voice).ToArray(),
                Moods = batch.Select(f => f.Keys.Mood).ToArray(),
                Persons = batch.Select(f => f.Keys.Person).ToArray(),
                Numbers = batch.Select(f => f.Keys.Number).ToArray(),
                Genders = batch.Select(f => f.Keys.Gender).ToArray(),
                Cases = batch.Select(f => f.Keys.Case).ToArray(),
                Degrees = batch.Select(f => f.Keys.Degree).ToArray(),
                Stems = batch.Select(f => f.Keys.Stem).ToArray(),
                HebrewForms = batch.Select(f => f.Keys.HebrewForm).ToArray(),
                States = batch.Select(f => f.Keys.State).ToArray(),
                Suffixes = batch.Select(f => f.Suffix).ToArray(),
                Forms = batch.Select(f => f.Form).ToArray(),
                FormKeys = batch.Select(f => f.FormKey).ToArray(),
                Spellings = batch.Select(f => string.Join(ArraySeparator, f.Spellings)).ToArray(),
                Occurrences = batch.Select(f => f.Occurrences).ToArray(),
            }, transaction, CommandTimeout, cancellationToken: token));
        }

        return inserted;
    }

    public Task<IReadOnlyList<AttestedAddition>> GetAttestedAdditionsAsync(CancellationToken token = default) =>
        GrammarFormAdditionStore.GetAttestedAsync(_factory, token);

    public async Task MarkFailedAsync(int runId, string error, CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."LemmaFormRebuilds" r
                           SET "FinishedAt" = clock_timestamp()
                             , "Error" = @Error
                           WHERE 1=1
                               AND r."Id" = @RunId
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(sql, new { Error = error, RunId = runId }, cancellationToken: token));
    }

    private sealed class RebuildLock(IDbConnection connection) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                const string sql = """
                                   SELECT pg_advisory_unlock(@LockClass, @RebuildLockKey)
                                   """;

                await connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, new { LockClass, RebuildLockKey }));
            }
            finally
            {
                connection.Dispose();
            }
        }
    }
}
