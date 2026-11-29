using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Infrastructure.Macula;

/// <summary>
/// Dapper access to <c>MaculaGreekTokens</c>/<c>MaculaHebrewTokens</c> (roadmap 0033.3, migration 0061). A load truncates the table and inserts the tokens in
/// batches of <see cref="BatchSize"/> rows from unnested arrays, all in one transaction. The referent ids travel as one space-separated string per row
/// (arrays of arrays do not unnest) and are split back in SQL. "Relation" is the placeholder <see cref="PlaceholderRelation"/> until 0033.4 derives it.
/// </summary>
public sealed class MaculaTokenRepository : IMaculaTokenRepository
{
    public const int BatchSize = 50_000;
    public const string PlaceholderRelation = "rel";

    private const int CommandTimeout = 900;

    private readonly IDbConnectionFactory _factory;

    public MaculaTokenRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<string?> GetImportedCommitAsync(string language, CancellationToken token = default)
    {
        var sql = language switch
        {
            MaculaLanguages.Greek => """
                                     SELECT i."Commit"
                                     FROM "unshackled-word"."MaculaImports" i
                                     WHERE i."Language" = @Language
                                       AND EXISTS (SELECT 1 FROM "unshackled-word"."MaculaGreekTokens")
                                     """,
            MaculaLanguages.Hebrew => """
                                      SELECT i."Commit"
                                      FROM "unshackled-word"."MaculaImports" i
                                      WHERE i."Language" = @Language
                                        AND EXISTS (SELECT 1 FROM "unshackled-word"."MaculaHebrewTokens")
                                      """,
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown MACULA language."),
        };

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(sql, new { Language = language }, cancellationToken: token));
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
                Relation = PlaceholderRelation,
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
            }, transaction, CommandTimeout, cancellationToken: token));
        }

        const string upsertImport = """
                                    INSERT INTO "unshackled-word"."MaculaImports" ("Language", "Commit", "TokenCount", "ImportedAt")
                                    VALUES (@Language, @Commit, @TokenCount, now())
                                    ON CONFLICT ("Language") DO UPDATE
                                        SET "Commit"     = EXCLUDED."Commit"
                                          , "TokenCount" = EXCLUDED."TokenCount"
                                          , "ImportedAt" = EXCLUDED."ImportedAt"
                                    """;

        await connection.ExecuteAsync(new CommandDefinition(upsertImport, new { Language = language, Commit = commit, TokenCount = tokens.Count },
            transaction, cancellationToken: token));

        transaction.Commit();
        return tokens.Count;
    }

    private const string TruncateGreek = """
                                         TRUNCATE TABLE "unshackled-word"."MaculaGreekTokens"
                                         """;

    private const string TruncateHebrew = """
                                          TRUNCATE TABLE "unshackled-word"."MaculaHebrewTokens"
                                          """;

    private const string InsertGreek = """
                                       INSERT INTO "unshackled-word"."MaculaGreekTokens" ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "Text", "Class", "Relation", "ReferentIds", "SubjectRefIds")
                                       SELECT u."Id"
                                            , u."BibleBookId"
                                            , u."Chapter"
                                            , u."Verse"
                                            , u."WordNo"
                                            , u."Text"
                                            , u."Class"
                                            , @Relation
                                            , string_to_array(NULLIF(u."Referent", ''), ' ')
                                            , string_to_array(NULLIF(u."SubjectRef", ''), ' ')
                                       FROM unnest(@Ids::varchar[], @BookIds::int2[], @Chapters::int2[], @Verses::int2[], @WordNos::int2[], @Texts::varchar[], @Classes::varchar[],
                                                   @Referents::text[], @SubjectRefs::text[])
                                           AS u ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "Text", "Class", "Referent", "SubjectRef")
                                       """;

    private const string InsertHebrew = """
                                        INSERT INTO "unshackled-word"."MaculaHebrewTokens" ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "MorphemeNo", "Text", "Class", "Relation", "ReferentIds", "SubjectRefIds")
                                        SELECT u."Id"
                                             , u."BibleBookId"
                                             , u."Chapter"
                                             , u."Verse"
                                             , u."WordNo"
                                             , u."MorphemeNo"
                                             , u."Text"
                                             , u."Class"
                                             , @Relation
                                             , string_to_array(NULLIF(u."Referent", ''), ' ')
                                             , string_to_array(NULLIF(u."SubjectRef", ''), ' ')
                                        FROM unnest(@Ids::varchar[], @BookIds::int2[], @Chapters::int2[], @Verses::int2[], @WordNos::int2[], @MorphemeNos::int2[], @Texts::varchar[], @Classes::varchar[],
                                                    @Referents::text[], @SubjectRefs::text[])
                                            AS u ("Id", "BibleBookId", "Chapter", "Verse", "WordNo", "MorphemeNo", "Text", "Class", "Referent", "SubjectRef")
                                        """;
}
