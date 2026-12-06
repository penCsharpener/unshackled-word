using Dapper;
using Npgsql;
using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0034.10: <see cref="VocabCompositionSync"/> on the database of the vocab seed. Every test runs on one transaction that is rolled back.
/// Set <c>UNSHACKLEDWORD_TEST_POSTGRES</c>, otherwise the tests are skipped.
/// </summary>
[Collection("VocabDatabase")]
public class VocabCompositionSyncDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static string? ConnectionString => Environment.GetEnvironmentVariable(EnvVar);

    private const string CountRows = """
        SELECT (SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks") + (SELECT count(*) FROM "unshackled-word"."StrongsCompositionLinks")
        """;

    [Fact]
    public async Task DryRun_WritesNothing_AndARealRunThenSecondRunWritesNothingMore()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        try
        {
            var before = await connection.ExecuteScalarAsync<long>(CountRows, transaction: transaction);
            var preview = await VocabCompositionSync.RunAsync(connection, transaction, true, null, TestContext.Current.CancellationToken);
            (await connection.ExecuteScalarAsync<long>(CountRows, transaction: transaction)).ShouldBe(before);

            var first = await VocabCompositionSync.RunAsync(connection, transaction, false, null, TestContext.Current.CancellationToken);
            Written(first).ShouldBe(Written(preview));

            var rows = await connection.ExecuteScalarAsync<long>(CountRows, transaction: transaction);
            var second = await VocabCompositionSync.RunAsync(connection, transaction, false, null, TestContext.Current.CancellationToken);

            Written(second).ShouldBe(0);
            (await connection.ExecuteScalarAsync<long>(CountRows, transaction: transaction)).ShouldBe(rows);
        }
        finally
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task AHumanSet_IsNeverReplaced_AndAStaleTextParseSetIsOnlyReplacedWhereItIsUnknown()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        try
        {
            var keys = (await connection.QueryAsync<string>("""
                SELECT sr."StrongsKey" FROM "unshackled-word"."VocabStrongsRoots" sr WHERE sr."Lang" = 'G' AND sr."Origin" = 'prefill' AND cardinality(sr."PrefixKeys") > 0 ORDER BY 1 LIMIT 3
                """, transaction: transaction)).ToList();
            Assert.SkipWhen(keys.Count < 3, "The vocab roots are not imported.");

            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = ANY(@Keys);
                DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = ANY(@Keys);
                INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source") VALUES (@Human, 'confirmed', 'primitive', 'human'), (@Unknown, 'confirmed', 'unknown', 'text-parse');
                INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source") VALUES (@Other, 'confirmed', 'links', 'text-parse');
                INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "Kind", "Source") VALUES (@Other, 'confirmed', 1, 'G9998', 'derivedFrom', 'text-parse');
                """, new { Keys = keys.ToArray(), Human = keys[0], Unknown = keys[1], Other = keys[2] }, transaction);

            await VocabCompositionSync.RunAsync(connection, transaction, false, null, TestContext.Current.CancellationToken);

            var checks = (await connection.QueryAsync<(string Key, string Status, string Outcome, string Source)>("""
                SELECT "Key", "Status", "Outcome", "Source" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = ANY(@Keys) ORDER BY "Key", "Status"
                """, new { Keys = keys.ToArray() }, transaction)).ToList();

            checks.ShouldContain((keys[0], "confirmed", "primitive", "human"));
            checks.ShouldContain((keys[1], "confirmed", "links", "vocab"));
            checks.ShouldContain((keys[2], "confirmed", "links", "text-parse"));
            checks.ShouldContain((keys[2], "proposed", "links", "vocab"));
            checks.Count.ShouldBe(4);
        }
        finally
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
    }

    private static int Written(UnshackledWord.Domain.WebApi.Maintainer.SeedStepReport report) =>
        report.Counts.GetValueOrDefault("inserted") + report.Counts.GetValueOrDefault("replaced") + report.Counts.GetValueOrDefault("proposed");
}
