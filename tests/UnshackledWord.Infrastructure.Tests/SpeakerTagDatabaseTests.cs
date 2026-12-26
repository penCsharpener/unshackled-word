using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Infrastructure.Speakers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0041.6 against a real Postgres: tags are written per occurrence, removed again and audited. Runs in one rolled-back transaction with a
/// verse no Bible has. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("speaker-database")]
public class SpeakerTagDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const int Verse = 43999001;

    [Fact]
    public async Task Two_words_at_one_position_are_tagged_and_reset_separately_with_audit_rows()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);

        var userId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES ('speaker-tag@example.org', 'speaker-tag@example.org', 'speaker-tag')
            RETURNING "Id"
            """, transaction: transaction);
        var speakerId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn") VALUES ('speaker-tag-test', 'test', 'test') RETURNING "Id"
            """, transaction: transaction);
        const string word = """
                            INSERT INTO "unshackled-word"."StepGreekWords" ("Id", "LxxRefId", "PositionInVerse", "Greek", "GreekNoDiacritics", "Transliteration",
                                "English", "Gloss", "Lemma", "LemmaNoDiacritics", "Editions", "Type", "DisambiguatedStrongs", "Morphology",
                                "IsInNestleAland", "IsInTextusReceptus", "IsInOther")
                            VALUES ((SELECT COALESCE(max("Id"), 0) + 1 FROM "unshackled-word"."StepGreekWords"), @Verse, 1, @Greek, '', '', '', '', '', '', '', '', '', '', true, true, false)
                            RETURNING "Id"
                            """;
        int[] ids =
        [
            await connection.ExecuteScalarAsync<int>(word, new { Verse, Greek = "λόγος" }, transaction),
            await connection.ExecuteScalarAsync<int>(word, new { Verse, Greek = "θεός" }, transaction),
        ];

        Task Apply(string action, Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan) =>
            SpeakerTagRepository.ApplyAsync(connection, transaction, new SpeakerTagWrite(false, 43, 999, userId, action), ids, plan, token);

        async Task<List<SpeakerStepValueRow>> Read()
        {
            var rows = await connection.QueryAsync<SpeakerStepValueRow>(SpeakerChapterSql.GreekValues, new { Ids = ids }, transaction);
            return rows.OrderBy(r => r.StepWordId).ToList();
        }

        await Apply("tags_set", words => SpeakerTagRules.Set(words.Where(w => w.Occurrence == 1), speakerId));
        var tagged = await Read();
        tagged.Select(w => (w.Occurrence, w.HasTag)).ShouldBe([((short)0, false), ((short)1, true)]);
        tagged[1].TagSpeakerId.ShouldBe(speakerId);
        tagged[1].TagSource.ShouldBe("human");

        // the same again changes nothing and writes no audit row
        await Apply("tags_set", words => SpeakerTagRules.Set(words.Where(w => w.Occurrence == 1), speakerId));
        await Apply("tags_reset", SpeakerTagRules.Reset);

        (await Read()).ShouldAllBe(w => !w.HasTag);
        var audit = await connection.QueryAsync<(string Action, bool Before, bool After)>("""
            SELECT "Action", "Before" IS NOT NULL, "After" IS NOT NULL
            FROM "unshackled-word"."SpeakerTagAudit"
            WHERE "UserId" = @userId
            ORDER BY "Id"
            """, new { userId }, transaction);
        audit.ShouldBe([("tags_set", false, true), ("tags_reset", true, false)]);

        await transaction.RollbackAsync(token);
    }
}
