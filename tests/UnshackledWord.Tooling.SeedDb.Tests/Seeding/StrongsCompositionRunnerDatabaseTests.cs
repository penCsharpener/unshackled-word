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

        // a Greek key the builder writes a set for, but not yet written; give it a human set and an ai set on another key
        var preview = await runner.RunAsync(true, token);
        var humanKey = preview.Diff.Added.Concat(preview.Diff.Changed).First(k => k.StartsWith('G'));
        var aiKey = preview.Diff.Added.Concat(preview.Diff.Changed).First(k => k != humanKey && k.StartsWith('G'));
        const string checks = """
            INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "UpdatedAt") VALUES (@Key, 'confirmed', 'primitive', @Source, now())
            """;
        await db.ExecuteAsync(checks, new[] { new { Key = humanKey, Source = "human" }, new { Key = aiKey, Source = "ai" } });

        try
        {
            var before = await db.ExecuteScalarAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks" """);
            await runner.RunAsync(true, token);
            (await db.ExecuteScalarAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks" """)).ShouldBe(before);

            var first = await runner.RunAsync(false, token);
            first.Diff.ProtectedKeys.ShouldContain(humanKey);
            first.Diff.ProtectedKeys.ShouldContain(aiKey);
            (await db.QueryAsync<string>("""SELECT "Source" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" IN (@H, @A) AND "Status" = 'confirmed' ORDER BY "Source" """, new { H = humanKey, A = aiKey }))
                .ShouldBe(["ai", "human"]);
            (await db.ExecuteScalarAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" IN (@H, @A) AND "Source" = 'text-parse' """, new { H = humanKey, A = aiKey })).ShouldBe(0);

            var second = await runner.RunAsync(false, token);
            second.Diff.Changes.ShouldBe(0);
            second.Diff.Unchanged.ShouldBeGreaterThan(0);
        }
        finally
        {
            await db.ExecuteAsync("""DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" IN (@H, @A) AND "Source" IN ('human', 'ai')""", new { H = humanKey, A = aiKey });
        }
    }
}
