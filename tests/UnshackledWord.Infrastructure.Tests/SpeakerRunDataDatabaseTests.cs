using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Infrastructure.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;
using UnshackledWord.Persistence.Postgres.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0041.8a against a real Postgres: the selection queries and packages of <c>speaker-tag</c>. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.</summary>
[Collection("speaker-database")]
public class SpeakerRunDataDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const int Verse = 43999001;

    [Fact]
    public async Task Gaps_and_uncertain_leave_out_confirmed_and_answered_words()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);

        // eight words of a verse no Bible has; 8 is uncertain, the others are gaps
        await connection.ExecuteAsync("""
            INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn") VALUES ('speaker-run-test', 'test', 'test');
            INSERT INTO "unshackled-word"."Elb1871Words" ("Id", "BibleBookId", "Chapter", "Verse", "HebRefId", "PositionInVerse", "WordInContext")
            VALUES ((SELECT COALESCE(max("Id"), 0) + 1 FROM "unshackled-word"."Elb1871Words"), 43, 999, 1, 43999001, 1, 'Wort');
            INSERT INTO "unshackled-word"."SpeakerSourceWords" ("LxxRefId", "Position", "Occurrence", "SpeakerId", "AltSpeakerIds", "Origin")
            SELECT 43999001, p, 0, NULL, NULL, 'open' FROM generate_series(1, 7) p;
            INSERT INTO "unshackled-word"."SpeakerSourceWords" ("LxxRefId", "Position", "Occurrence", "SpeakerId", "AltSpeakerIds", "Origin")
            SELECT 43999001, 8, 0, s."Id", ARRAY[s."Id"], 'span' FROM "unshackled-word"."Speakers" s WHERE s."Key" = 'speaker-run-test';
            INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source")
            VALUES (43999001, 2, 0, 'confirmed', NULL, '00000000', 'human')
                 , (43999001, 7, 0, 'proposed', NULL, '00000000', 'ai');
            """, transaction: transaction);

        const string item = """
                            INSERT INTO "unshackled-word"."SpeakerRunItems" ("BibleBookId", "Chapter", "FirstVerse", "Kind", "Words", "BaseHash", "State", "DecidedByUserId")
                            SELECT 43, 999, 1, @Kind, jsonb_build_array(jsonb_build_object('lxxRefId', @Verse, 'position', @Position, 'occurrence', 0)), repeat('0', 64), @State,
                                   CASE WHEN @State = 'rejected' THEN (SELECT min("Id") FROM "unshackled-word"."Users") END
                            """;
        await connection.ExecuteAsync("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES ('speaker-run@example.org', 'speaker-run@example.org', 'speaker-run')
            """, transaction: transaction);
        foreach (var (position, kind, state) in new[]
                 {
                     (3, "narrator", (string?)"pending"), (4, "narrator", "rejected"), (5, "unknown", null), (6, "invalid", null), (7, "narrator", "superseded"),
                 })
        {
            await connection.ExecuteAsync(item, new { Kind = kind, State = state, Verse, Position = position }, transaction);
        }

        async Task<List<int>> Asked(bool gaps, bool askAgain) =>
            (await connection.QueryAsync<SpeakerRunWordRow>(SpeakerRunDataRepository.AskedWords,
                new { From = Verse, To = Verse + 1, Gaps = gaps, AskAgain = askAgain }, transaction))
            .Where(w => w.HebRefId == Verse).Select(w => w.Position).ToList();

        (await Asked(true, false)).ShouldBe([1, 6, 7]);
        (await Asked(true, true)).ShouldBe([1, 3, 4, 5, 6, 7]);
        (await Asked(false, false)).ShouldBe([8]);

        var answered = await connection.QueryAsync<SpeakerAnsweredWordRow>(SpeakerRunDataRepository.AnsweredWords, new { LxxRefIds = new[] { Verse } }, transaction);
        answered.OrderBy(a => a.Position).Select(a => (a.Position, a.Pending)).ShouldBe([(3, true), (4, false), (5, false)]);

        // the speakers of a chapter: source and confirmed tags, also a tag on a word the source gives to the narrator
        await connection.ExecuteAsync("""
            INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source")
            SELECT 43999001, 9, 0, 'confirmed', s."Id", '00000000', 'human' FROM "unshackled-word"."Speakers" s WHERE s."Key" = 'speaker-run-test'
            """, transaction: transaction);
        var counts = await connection.QueryAsync<SpeakerChapterCount>(SpeakerRunDataRepository.ChapterSpeakers, new { From = Verse, To = Verse + 1 }, transaction);
        counts.Select(c => (c.StepChapter, c.Words)).ShouldBe([(43999, 2)]);

        await transaction.RollbackAsync(token);
    }

    /// <summary>Needs the imported texts and speaker data without own tags or items (05c "Measured counts").</summary>
    [Fact]
    public async Task Imported_data_gives_the_measured_passages_and_the_package_of_John_8_41()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            var ready = await connection.ExecuteScalarAsync<bool>("""
                SELECT EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerSourceWords" WHERE "LxxRefId" = 43008041)
                    AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerWordTags")
                    AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerRunItems")
                """);
            Assert.SkipUnless(ready, "The speaker data is not imported, or the database has own tags or items.");
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:PostgresConnection"] = connectionString })
            .Build();
        var factory = new PostgresDbConnectionFactory(configuration, NullLogger<PostgresDbConnectionFactory>.Instance);
        var data = new SpeakerRunDataRepository(factory);
        var loader = new SpeakerPackageLoader(data, new VerseMappingRepository(new DbReader(factory, NullLogger<DbReader>.Instance), factory),
            new SpeakerChapterRepository(factory));

        var gaps = await data.GetAskedWordsAsync(SpeakerRunSelections.Gaps, null, false, token);
        var passages = SpeakerRunPassages.Group(gaps.Select(w => w.HebRefId));
        (gaps.Count, gaps.Select(w => w.HebRefId).Distinct().Count(), passages.Count).ShouldBe((8644, 768, 522));
        var uncertain = await data.GetAskedWordsAsync(SpeakerRunSelections.Uncertain, null, false, token);
        (uncertain.Count, SpeakerRunPassages.Group(uncertain.Select(w => w.HebRefId)).Count).ShouldBe((16383, 292));

        var request = new SpeakerPackageRequest(SpeakerRunPassages.Group([43008041]).Single());
        var task = (await loader.LoadAsync([request], SpeakerRunSelections.Gaps, false, token)).Single()!;
        var json = SpeakerPackage.Json([new SpeakerRequestTask("1", task)]);
        TestContext.Current.TestOutputHelper?.WriteLine(json);

        task.Answer.ShouldBe("11-20");
        task.Verses.Select(v => v.Reference).ShouldBe(["8,39", "8,40", "8,41", "8,42", "8,43"]);
        task.Verses[2].Text.Normalize().ShouldBe("[jesus~] 1:ὑμεῖς 2:ποιεῖτε 3:τὰ 4:ἔργα 5:τοῦ 6:πατρὸς 7:ὑμῶν. [narrator~] 8:εἶπαν 9:οὖν 10:αὐτῷ· [?] 11:ἡμεῖς 12:ἐκ "
            + "13:πορνείας 14:οὐ 15:γεγεννήμεθα· 16:ἕνα 17:πατέρα 18:ἔχομεν 19:τὸν 20:θεόν.".Normalize());
        task.Speakers.Take(5).Select(s => s.Key).ShouldBe(["jesus", "jews-who-had-believed-jesus", "god", "abraham", "children"]);
    }
}
