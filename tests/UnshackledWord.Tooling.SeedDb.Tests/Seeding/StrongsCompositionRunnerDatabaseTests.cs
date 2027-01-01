using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Seeding.Derived;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

/// <summary>
/// The runner against a migrated database with the STEP lexicon and <c>StrongsDictionary</c> (roadmap 0034.7). It rewrites the text-parse rows. Needs
/// <c>UNSHACKLEDWORD_TEST_POSTGRES</c> and is skipped otherwise (also when the lexicon or the dictionary is empty).
/// </summary>
public class StrongsCompositionRunnerDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string RootKey = "G99901";
    private const string FreeKey = "G99902";
    private const string HumanKey = "G99903";
    private const string AiKey = "G99904";

    [Fact]
    public async Task A_dry_run_writes_nothing_a_second_run_changes_nothing_and_human_and_ai_sets_survive()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrEmpty(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;

        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            return (IDbConnection)connection;
        });
        var runner = new StrongsCompositionRunner(factory, NullLogger<StrongsCompositionRunner>.Instance);
        using var db = new NpgsqlConnection(connectionString);

        var lexicon = await db.ExecuteScalarAsync<int>("""SELECT count(*) FROM "unshackled-word"."StepStrongsLexicon" """);
        var dictionary = await db.ExecuteScalarAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsDictionary" """);
        Assert.SkipWhen(lexicon == 0 || dictionary == 0, "The STEP lexicon and StrongsDictionary must be imported.");

        // The dev database normally holds every set the builder derives, so a run has nothing new to write. The test therefore brings its own
        // Greek entries (numbers far above the real ones): a primitive root and three compounds of it, one free, one with a human and one with an ai set.
        var keys = new[] { RootKey, FreeKey, HumanKey, AiKey };
        await RemoveOwnRowsAsync(db, keys);

        try
        {
            foreach (var key in keys)
            {
                await db.ExecuteAsync("""
                    INSERT INTO "unshackled-word"."StepStrongsLexicon" ("LanguageId", "Number", "OriginalWord", "OriginalWordNoDiacritics", "Transliteration", "Morphology", "Gloss")
                    VALUES (2, @Number, 'test', 'test', 'test', 'test', 'composition runner test')
                    """, new { Number = int.Parse(key[1..]) });
                await db.ExecuteAsync("""
                    INSERT INTO "unshackled-word"."StrongsDictionary" ("Key", "Lemma", "Derivation", "Commit")
                    VALUES (@Key, 'test', @Derivation, 'test')
                    """, new { Key = key, Derivation = key == RootKey ? "a primary word;" : $"from {RootKey} (test);" });
            }

            const string checks = """
                INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "UpdatedAt") VALUES (@Key, 'confirmed', 'primitive', @Source, now())
                """;
            await db.ExecuteAsync(checks, new[] { new { Key = HumanKey, Source = "human" }, new { Key = AiKey, Source = "ai" } });

            const string countRows = """
                SELECT (SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks") + (SELECT count(*) FROM "unshackled-word"."StrongsCompositionLinks")
                """;
            var before = await db.ExecuteScalarAsync<int>(countRows);
            var preview = await runner.RunAsync(true, token);
            preview.Diff.Added.ShouldContain(RootKey);
            preview.Diff.Added.ShouldContain(FreeKey);
            (await db.ExecuteScalarAsync<int>(countRows)).ShouldBe(before);

            var first = await runner.RunAsync(false, token);
            first.Diff.ProtectedKeys.ShouldContain(HumanKey);
            first.Diff.ProtectedKeys.ShouldContain(AiKey);
            (await db.QueryAsync<string>("""SELECT "Source" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" IN (@H, @A) AND "Status" = 'confirmed' ORDER BY "Source" """, new { H = HumanKey, A = AiKey }))
                .ShouldBe(["ai", "human"]);
            (await db.ExecuteScalarAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" IN (@H, @A) AND "Source" = 'text-parse' """, new { H = HumanKey, A = AiKey })).ShouldBe(0);
            // the unprotected entries are written, so the protected ones would have been without their human and ai sets
            (await db.ExecuteScalarAsync<string>("""SELECT "Source" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @Key AND "Status" = 'confirmed' """, new { Key = RootKey }))
                .ShouldBe("text-parse");
            (await db.ExecuteScalarAsync<string>("""SELECT "ComponentKey" FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @Key AND "Status" = 'confirmed' AND "Source" = 'text-parse' """, new { Key = FreeKey }))
                .ShouldBe(RootKey);

            var second = await runner.RunAsync(false, token);
            second.Diff.Changes.ShouldBe(0);
            second.Diff.Unchanged.ShouldBeGreaterThan(0);
        }
        finally
        {
            await RemoveOwnRowsAsync(db, keys);
        }
    }

    private static async Task RemoveOwnRowsAsync(NpgsqlConnection db, string[] keys)
    {
        await db.ExecuteAsync("""DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = ANY(@Keys)""", new { Keys = keys });
        await db.ExecuteAsync("""DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = ANY(@Keys)""", new { Keys = keys });
        await db.ExecuteAsync("""DELETE FROM "unshackled-word"."StrongsDictionary" WHERE "Key" = ANY(@Keys)""", new { Keys = keys });
        await db.ExecuteAsync("""DELETE FROM "unshackled-word"."StepStrongsLexicon" WHERE "StrongsKey" = ANY(@Keys)""", new { Keys = keys });
    }
}
