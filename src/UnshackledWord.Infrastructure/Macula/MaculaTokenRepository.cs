using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Infrastructure.Macula;

/// <summary>
/// Dapper access to <c>MaculaGreekTokens</c>/<c>MaculaHebrewTokens</c> (roadmap 0033.3, migration 0061). A load truncates the table and inserts the tokens in
/// batches of <see cref="BatchSize"/> rows from unnested arrays, all in one transaction. The referent ids travel as one space-separated string per row
/// (arrays of arrays do not unnest) and are split back in SQL. Head, label and elision come from the syntax trees (0033.4); the STEP word follows from the
/// alignment (<see cref="SetStepWordIdsAsync"/>), which runs per book.
/// </summary>
public sealed class MaculaTokenRepository : IMaculaTokenRepository
{
    public const int BatchSize = 50_000;
    private const int CommandTimeout = 900;

    private readonly IDbConnectionFactory _factory;

    public MaculaTokenRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<MaculaImportState?> GetImportStateAsync(string language, CancellationToken token = default)
    {
        var sql = language switch
        {
            MaculaLanguages.Greek => """
                                     SELECT i."Commit"
                                          , i."ColumnsVersion"::int AS "ColumnsVersion"
                                     FROM "unshackled-word"."MaculaImports" i
                                     WHERE i."Language" = @Language
                                       AND EXISTS (SELECT 1 FROM "unshackled-word"."MaculaGreekTokens" t WHERE t."HeadId" IS NOT NULL)
                                     """,
            MaculaLanguages.Hebrew => """
                                      SELECT i."Commit"
                                           , i."ColumnsVersion"::int AS "ColumnsVersion"
                                      FROM "unshackled-word"."MaculaImports" i
                                      WHERE i."Language" = @Language
                                        AND EXISTS (SELECT 1 FROM "unshackled-word"."MaculaHebrewTokens" t WHERE t."HeadId" IS NOT NULL)
                                      """,
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
        };

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleOrDefaultAsync<MaculaImportState?>(new CommandDefinition(sql, new { Language = language }, cancellationToken: token));
    }

    public async Task<int> ReplaceAsync(string language, string commit, IReadOnlyList<MaculaToken> tokens, CancellationToken token = default)
    {
        var (truncate, insert) = language switch
        {
            MaculaLanguages.Greek => (TruncateGreek, InsertGreek),
            MaculaLanguages.Hebrew => (TruncateHebrew, InsertHebrew),
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
        };

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await connection.ExecuteAsync(new CommandDefinition(truncate, null, transaction, CommandTimeout, cancellationToken: token));

        foreach (var batch in tokens.Chunk(BatchSize))
        {
            token.ThrowIfCancellationRequested();

            await connection.ExecuteAsync(new CommandDefinition(insert, new
            {
                Ids = batch.Select(t => t.Id).ToArray(),
                BookIds = batch.Select(t => (short)t.BibleBookId).ToArray(),
                Chapters = batch.Select(t => (short)t.Chapter).ToArray(),
                Verses = batch.Select(t => (short)t.Verse).ToArray(),
                WordNos = batch.Select(t => (short)t.WordNo).ToArray(),
                MorphemeNos = batch.Select(t => (short)(t.MorphemeNo ?? 0)).ToArray(),
                Texts = batch.Select(t => t.Text).ToArray(),
                Classes = batch.Select(t => t.Class).ToArray(),
                Referents = batch.Select(t => string.Join(' ', t.ReferentIds)).ToArray(),
                SubjectRefs = batch.Select(t => string.Join(' ', t.SubjectRefIds)).ToArray(),
                HeadIds = batch.Select(t => t.HeadId).ToArray(),
                Relations = batch.Select(t => t.Relation).ToArray(),
                Elided = batch.Select(t => t.HeadElided).ToArray(),
                LxxForms = batch.Select(t => t.Greek).ToArray(),
                LxxStrongs = batch.Select(t => t.GreekStrongs).ToArray(),
            }, transaction, CommandTimeout, cancellationToken: token));
        }

        const string upsertImport = """
                                    INSERT INTO "unshackled-word"."MaculaImports" ("Language", "Commit", "TokenCount", "ColumnsVersion", "ImportedAt")
                                    VALUES (@Language, @Commit, @TokenCount, @ColumnsVersion, now())
                                    ON CONFLICT ("Language") DO UPDATE
                                        SET "Commit"         = EXCLUDED."Commit"
                                          , "TokenCount"     = EXCLUDED."TokenCount"
                                          , "ColumnsVersion" = EXCLUDED."ColumnsVersion"
                                          , "ImportedAt"     = EXCLUDED."ImportedAt"
                                    """;

        await connection.ExecuteAsync(new CommandDefinition(upsertImport,
            new { Language = language, Commit = commit, TokenCount = tokens.Count, ColumnsVersion = (short)MaculaColumns.VersionOf(language) }, transaction, cancellationToken: token));

        transaction.Commit();
        return tokens.Count;
    }

    public async Task<int> RefreshLxxSourceAsync(IReadOnlyList<MaculaToken> tokens, CancellationToken token = default)
    {
        const string update = """
                              UPDATE "unshackled-word"."MaculaHebrewTokens" t
                              SET "LxxSourceForm"    = NULLIF(u."Form", '')
                                , "LxxSourceStrongs" = NULLIF(u."Strongs", '')
                              FROM unnest(@Ids::varchar[], @Forms::varchar[], @Strongs::varchar[]) AS u ("Id", "Form", "Strongs")
                              WHERE t."Id" = u."Id"
                              """;

        const string setVersion = """
                                  UPDATE "unshackled-word"."MaculaImports"
                                  SET "ColumnsVersion" = @ColumnsVersion
                                  WHERE "Language" = @Language
                                  RETURNING "TokenCount"
                                  """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var updated = 0;
        foreach (var batch in tokens.Chunk(BatchSize))
        {
            token.ThrowIfCancellationRequested();
            updated += await connection.ExecuteAsync(new CommandDefinition(update, new
            {
                Ids = batch.Select(t => t.Id).ToArray(),
                Forms = batch.Select(t => t.Greek).ToArray(),
                Strongs = batch.Select(t => t.GreekStrongs).ToArray(),
            }, transaction, CommandTimeout, cancellationToken: token));
        }

        var expected = await connection.QuerySingleAsync<int>(new CommandDefinition(setVersion,
            new { Language = MaculaLanguages.Hebrew, ColumnsVersion = (short)MaculaColumns.Hebrew }, transaction, cancellationToken: token));
        if (updated != expected)
        {
            transaction.Rollback();
            throw new InvalidOperationException($"MACULA Hebrew: {updated} tokens found for the new columns, but {expected} were imported. Nothing was changed.");
        }

        transaction.Commit();
        return updated;
    }

    public async Task<IReadOnlyList<MaculaAlignToken>> GetAlignmentTokensAsync(string language, int bibleBookId, CancellationToken token = default)
    {
        var sql = language switch
        {
            MaculaLanguages.Greek => """
                                     SELECT t."Id"
                                          , t."Chapter"::int AS "Chapter"
                                          , t."Verse"::int AS "Verse"
                                          , t."WordNo"::int AS "WordNo"
                                          , t."Text"
                                     FROM "unshackled-word"."MaculaGreekTokens" t
                                     WHERE t."BibleBookId" = @BibleBookId
                                     ORDER BY t."Chapter", t."Verse", t."WordNo", t."Id"
                                     """,
            MaculaLanguages.Hebrew => """
                                      SELECT t."Id"
                                           , t."Chapter"::int AS "Chapter"
                                           , t."Verse"::int AS "Verse"
                                           , t."WordNo"::int AS "WordNo"
                                           , t."Text"
                                      FROM "unshackled-word"."MaculaHebrewTokens" t
                                      WHERE t."BibleBookId" = @BibleBookId
                                      ORDER BY t."Chapter", t."Verse", t."WordNo", t."MorphemeNo"
                                      """,
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
        };

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<MaculaAlignToken>(new CommandDefinition(sql, new { BibleBookId = (short)bibleBookId }, commandTimeout: CommandTimeout, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<StepAlignWord>> GetStepWordsAsync(string language, int bibleBookId, CancellationToken token = default)
    {
        var sql = language switch
        {
            MaculaLanguages.Greek => """
                                     SELECT w."Id"
                                          , (w."LxxRefId" / 1000) % 1000 AS "Chapter"
                                          , w."LxxRefId" % 1000 AS "Verse"
                                          , w."Greek" AS "Text"
                                     FROM "unshackled-word"."StepGreekWords" w
                                     WHERE w."LxxRefId" >= @From AND w."LxxRefId" < @To
                                     ORDER BY w."LxxRefId", w."PositionInVerse", w."Id"
                                     """,
            MaculaLanguages.Hebrew => """
                                      SELECT w."Id"
                                           , COALESCE(w."AltChapter", (w."LxxRefId" / 1000) % 1000) AS "Chapter"
                                           , COALESCE(w."AltVerse", w."LxxRefId" % 1000) AS "Verse"
                                           , w."Hebrew" AS "Text"
                                      FROM "unshackled-word"."StepHebrewWords" w
                                      WHERE w."LxxRefId" >= @From AND w."LxxRefId" < @To
                                      ORDER BY w."LxxRefId", w."PositionInVerse", w."Id"
                                      """,
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
        };

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<StepAlignWord>(new CommandDefinition(sql, new { From = bibleBookId * 1_000_000, To = (bibleBookId + 1) * 1_000_000 },
            commandTimeout: CommandTimeout, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<int> SetStepWordIdsAsync(string language, IReadOnlyList<string> tokenIds, IReadOnlyList<int?> stepWordIds, CancellationToken token = default)
    {
        var sql = language switch
        {
            MaculaLanguages.Greek => """
                                     UPDATE "unshackled-word"."MaculaGreekTokens" t
                                     SET "StepWordId" = u."StepWordId"
                                     FROM unnest(@Ids::varchar[], @StepWordIds::int4[]) AS u ("Id", "StepWordId")
                                     WHERE t."Id" = u."Id"
                                       AND t."StepWordId" IS DISTINCT FROM u."StepWordId"
                                     """,
            MaculaLanguages.Hebrew => """
                                      UPDATE "unshackled-word"."MaculaHebrewTokens" t
                                      SET "StepWordId" = u."StepWordId"
                                      FROM unnest(@Ids::varchar[], @StepWordIds::int4[]) AS u ("Id", "StepWordId")
                                      WHERE t."Id" = u."Id"
                                        AND t."StepWordId" IS DISTINCT FROM u."StepWordId"
                                      """,
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
        };

        var changed = 0;
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        for (var offset = 0; offset < tokenIds.Count; offset += BatchSize)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(BatchSize, tokenIds.Count - offset);
            changed += await connection.ExecuteAsync(new CommandDefinition(sql, new
            {
                Ids = tokenIds.Skip(offset).Take(count).ToArray(),
                StepWordIds = stepWordIds.Skip(offset).Take(count).ToArray(),
            }, transaction, CommandTimeout, cancellationToken: token));
        }

        transaction.Commit();
        return changed;
    }

    public async Task<bool> HasTokensAsync(string language, CancellationToken token = default)
    {
        var sql = language switch
        {
            MaculaLanguages.Greek => """
                                     SELECT EXISTS (SELECT 1 FROM "unshackled-word"."MaculaGreekTokens")
                                     """,
            MaculaLanguages.Hebrew => """
                                      SELECT EXISTS (SELECT 1 FROM "unshackled-word"."MaculaHebrewTokens")
                                      """,
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
        };

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleAsync<bool>(new CommandDefinition(sql, cancellationToken: token));
    }

    private const string TruncateGreek = """
                                         TRUNCATE TABLE "unshackled-word"."MaculaGreekTokens"
                                         """;

    private const string TruncateHebrew = """
                                          TRUNCATE TABLE "unshackled-word"."MaculaHebrewTokens"
                                          """;

    private const string InsertGreek = """
                                       INSERT INTO "unshackled-word"."MaculaGreekTokens" ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "Text", "Class", "HeadId", "Relation", "HeadElided", "ReferentIds", "SubjectRefIds")
                                       SELECT u."Id"
                                            , u."BibleBookId"
                                            , u."Chapter"
                                            , u."Verse"
                                            , u."WordNo"
                                            , u."Text"
                                            , u."Class"
                                            , u."HeadId"
                                            , u."Relation"
                                            , u."HeadElided"
                                            , string_to_array(NULLIF(u."Referent", ''), ' ')
                                            , string_to_array(NULLIF(u."SubjectRef", ''), ' ')
                                       FROM unnest(@Ids::varchar[], @BookIds::int2[], @Chapters::int2[], @Verses::int2[], @WordNos::int2[], @Texts::varchar[], @Classes::varchar[],
                                                   @Referents::text[], @SubjectRefs::text[], @HeadIds::varchar[], @Relations::varchar[], @Elided::bool[])
                                           AS u ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "Text", "Class", "Referent", "SubjectRef", "HeadId", "Relation", "HeadElided")
                                       """;

    private const string InsertHebrew = """
                                        INSERT INTO "unshackled-word"."MaculaHebrewTokens" ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "MorphemeNo", "Text", "Class", "HeadId", "Relation", "HeadElided", "ReferentIds", "SubjectRefIds", "LxxSourceForm", "LxxSourceStrongs")
                                        SELECT u."Id"
                                             , u."BibleBookId"
                                             , u."Chapter"
                                             , u."Verse"
                                             , u."WordNo"
                                             , u."MorphemeNo"
                                             , u."Text"
                                             , u."Class"
                                             , u."HeadId"
                                             , u."Relation"
                                             , u."HeadElided"
                                             , string_to_array(NULLIF(u."Referent", ''), ' ')
                                             , string_to_array(NULLIF(u."SubjectRef", ''), ' ')
                                             , NULLIF(u."LxxForm", '')
                                             , NULLIF(u."LxxStrongs", '')
                                        FROM unnest(@Ids::varchar[], @BookIds::int2[], @Chapters::int2[], @Verses::int2[], @WordNos::int2[], @MorphemeNos::int2[], @Texts::varchar[], @Classes::varchar[],
                                                    @Referents::text[], @SubjectRefs::text[], @HeadIds::varchar[], @Relations::varchar[], @Elided::bool[], @LxxForms::varchar[], @LxxStrongs::varchar[])
                                            AS u ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "MorphemeNo", "Text", "Class", "Referent", "SubjectRef", "HeadId", "Relation", "HeadElided", "LxxForm", "LxxStrongs")
                                        """;
}
