using System.Globalization;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;

namespace UnshackledWord.Infrastructure.Speakers;

/// <summary>See <see cref="ISpeakerSourceRepository"/>.</summary>
public sealed class SpeakerSourceRepository : ISpeakerSourceRepository
{
    private const int BatchSize = 10_000;
    private const int CommandTimeout = 600;

    private readonly IDbConnectionFactory _factory;

    public SpeakerSourceRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyDictionary<string, int>> GetSpeakerIdsBySourceNameAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT "SourceName", "SpeakerId"
                           FROM "unshackled-word"."SpeakerSourceNames"
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<(string SourceName, int SpeakerId)>(new CommandDefinition(sql, cancellationToken: token));
        return rows.ToDictionary(r => r.SourceName, r => r.SpeakerId, StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<SpeakerStepWord>> GetStepWordsAsync(int bibleBookId, CancellationToken token = default)
    {
        var sql = bibleBookId >= 40
            ? """
              SELECT w."Id"
                   , w."LxxRefId"
                   , w."PositionInVerse" AS "Position"
                   , (row_number() OVER (PARTITION BY w."LxxRefId", w."PositionInVerse" ORDER BY w."Id") - 1)::int4 AS "Occurrence"
                   , (w."LxxRefId" / 1000) % 1000 AS "Chapter"
                   , w."LxxRefId" % 1000 AS "Verse"
                   , w."Greek" AS "Text"
              FROM "unshackled-word"."StepGreekWords" w
              WHERE w."LxxRefId" >= @From AND w."LxxRefId" < @To
              ORDER BY w."LxxRefId", w."PositionInVerse", w."Id"
              """
            : """
              SELECT w."Id"
                   , w."LxxRefId"
                   , w."PositionInVerse" AS "Position"
                   , (row_number() OVER (PARTITION BY w."LxxRefId", w."PositionInVerse" ORDER BY w."Id") - 1)::int4 AS "Occurrence"
                   , COALESCE(w."AltChapter", (w."LxxRefId" / 1000) % 1000) AS "Chapter"
                   , COALESCE(w."AltVerse", w."LxxRefId" % 1000) AS "Verse"
                   , w."Hebrew" AS "Text"
              FROM "unshackled-word"."StepHebrewWords" w
              WHERE w."LxxRefId" >= @From AND w."LxxRefId" < @To
              ORDER BY w."LxxRefId", COALESCE(w."AltChapter", (w."LxxRefId" / 1000) % 1000), COALESCE(w."AltVerse", w."LxxRefId" % 1000), w."PositionInVerse", w."Id"
              """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<SpeakerStepWord>(new CommandDefinition(sql,
            new { From = bibleBookId * 1_000_000, To = (bibleBookId + 1) * 1_000_000 }, commandTimeout: CommandTimeout, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<bool> HasImportAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerImports")
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, cancellationToken: token));
    }

    public async Task<bool> ReplaceAsync(IReadOnlyList<SpeakerSourceRow> rows, IReadOnlyList<SpeakerImportMarker> imports, CancellationToken token = default)
    {
        const string selectRows = """
                                  SELECT "LxxRefId", "Position", "Occurrence"::int4, "SpeakerId", "AltSpeakerIds"::text AS "Alt", "Origin"
                                  FROM "unshackled-word"."SpeakerSourceWords"
                                  """;
        const string selectImports = """
                                     SELECT "Source", "Commit"
                                     FROM "unshackled-word"."SpeakerImports"
                                     """;
        const string truncate = """
                                TRUNCATE "unshackled-word"."SpeakerSourceWords", "unshackled-word"."SpeakerImports"
                                """;
        const string insertRows = """
                                  INSERT INTO "unshackled-word"."SpeakerSourceWords" ("LxxRefId", "Position", "Occurrence", "SpeakerId", "AltSpeakerIds", "Origin")
                                  SELECT u."LxxRefId", u."Position", u."Occurrence", u."SpeakerId", u."Alt"::int4[], u."Origin"
                                  FROM unnest(@LxxRefIds::int4[], @Positions::int4[], @Occurrences::int4[], @SpeakerIds::int4[], @Alts::text[], @Origins::varchar[])
                                           AS u ("LxxRefId", "Position", "Occurrence", "SpeakerId", "Alt", "Origin")
                                  """;
        const string insertImport = """
                                    INSERT INTO "unshackled-word"."SpeakerImports" ("Source", "Commit")
                                    VALUES (@Source, @Commit)
                                    """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var stored = (await connection.QueryAsync<(int LxxRefId, int Position, int Occurrence, int? SpeakerId, string? Alt, string Origin)>(
            new CommandDefinition(selectRows, null, transaction, CommandTimeout, cancellationToken: token))).ToHashSet();
        var markers = (await connection.QueryAsync<(string Source, string Commit)>(
            new CommandDefinition(selectImports, null, transaction, CommandTimeout, cancellationToken: token))).ToHashSet();
        var wanted = rows.Select(r => (r.LxxRefId, r.Position, r.Occurrence, r.SpeakerId, Alt: ArrayLiteral(r.AltSpeakerIds), r.Origin)).ToList();
        if (stored.Count == wanted.Count && stored.SetEquals(wanted) && markers.SetEquals(imports.Select(i => (i.Source, i.Commit))))
        {
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition(truncate, null, transaction, CommandTimeout, cancellationToken: token));
        foreach (var batch in wanted.Chunk(BatchSize))
        {
            token.ThrowIfCancellationRequested();
            await connection.ExecuteAsync(new CommandDefinition(insertRows, new
            {
                LxxRefIds = batch.Select(r => r.LxxRefId).ToArray(),
                Positions = batch.Select(r => r.Position).ToArray(),
                Occurrences = batch.Select(r => r.Occurrence).ToArray(),
                SpeakerIds = batch.Select(r => r.SpeakerId).ToArray(),
                Alts = batch.Select(r => r.Alt).ToArray(),
                Origins = batch.Select(r => r.Origin).ToArray(),
            }, transaction, CommandTimeout, cancellationToken: token));
        }

        await connection.ExecuteAsync(new CommandDefinition(insertImport, imports, transaction, CommandTimeout, cancellationToken: token));
        transaction.Commit();
        return true;
    }

    public async Task ReplaceReportAsync(IReadOnlyList<SpeakerImportBook> books, CancellationToken token = default)
    {
        const string delete = """
                              DELETE FROM "unshackled-word"."SpeakerImportBooks"
                              """;
        const string insert = """
                              INSERT INTO "unshackled-word"."SpeakerImportBooks" ("BibleBookId", "SourceWords", "Aligned", "WithSpeaker", "Filled", "Open", "SpansKept", "SpansCorrected", "SpansOpened")
                              VALUES (@BibleBookId, @SourceWords, @Aligned, @WithSpeaker, @Filled, @Open, @SpansKept, @SpansCorrected, @SpansOpened)
                              """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync(new CommandDefinition(delete, null, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(insert, books, transaction, cancellationToken: token));
        transaction.Commit();
    }

    /// <summary>The text Postgres prints for an <c>int4[]</c>, or null for none.</summary>
    private static string? ArrayLiteral(IReadOnlyList<int> ids) =>
        ids.Count == 0 ? null : "{" + string.Join(',', ids.Select(i => i.ToString(CultureInfo.InvariantCulture))) + "}";
}
