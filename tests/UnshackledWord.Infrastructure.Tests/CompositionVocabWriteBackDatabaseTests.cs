using Dapper;
using Npgsql;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0034.11: <see cref="CompositionVocabWriteBack"/> on the database of the vocab seed. Every test runs on one transaction that is rolled back.
/// Set <c>UNSHACKLEDWORD_TEST_POSTGRES</c>, otherwise the tests are skipped.
/// </summary>
[Collection("VocabDatabase")]
public class CompositionVocabWriteBackDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static string? ConnectionString => Environment.GetEnvironmentVariable(EnvVar);

    // Greek main keys of active entries whose root is a prefill with prefixes (they have a root that differs from "the word is primitive")
    private const string PrefixedKeys = """
        SELECT er."MainStrongsKey"
        FROM "unshackled-word"."VocabEntryRoots" er
            JOIN "unshackled-word"."VocabEntries" e ON e."Id" = er."VocabEntryId" AND e."RetiredAt" IS NULL
        WHERE er."Track" = 'G' AND er."Origin" = 'prefill' AND cardinality(er."PrefixKeys") > 0
        ORDER BY 1
        LIMIT 4
        """;

    // an active Greek entry that has no root row and whose key is not the root of another entry
    private const string RootlessKey = """
        SELECT mk."StrongsKey"
        FROM (SELECT DISTINCT ON (vs."VocabEntryId") vs."VocabEntryId", vs."StrongsKey" FROM "unshackled-word"."VocabStrongs" vs ORDER BY vs."VocabEntryId", vs."Occurrences" DESC, vs."StrongsKey") mk
            JOIN "unshackled-word"."VocabEntries" e ON e."Id" = mk."VocabEntryId" AND e."RetiredAt" IS NULL AND e."Track" = 'G'
            LEFT JOIN "unshackled-word"."VocabEntryRoots" er ON er."VocabEntryId" = e."Id"
        WHERE er."VocabRootId" IS NULL AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."VocabRoots" r WHERE r."StrongsKey" = mk."StrongsKey")
        ORDER BY e."Id"
        LIMIT 1
        """;

    private const string CountRoot = """
        SELECT (SELECT count(*) FROM "unshackled-word"."VocabStrongsRoots") + (SELECT count(*) FROM "unshackled-word"."VocabEntryChanges" WHERE "Kind" = 'root')
        """;

    [Fact]
    public async Task ADryRunWritesNothing_ARealRunInsertsTheMissingRootAsManual_AndASecondRunWritesNothingMore()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        try
        {
            var key = await connection.QueryFirstOrDefaultAsync<string>(RootlessKey, transaction: transaction);
            Assert.SkipWhen(key is null, "The vocab list has no entry without a root.");

            await connection.ExecuteAsync("""
                -- all sets, not only those of the test: the write-back walks every set and its report lists are capped
                DELETE FROM "unshackled-word"."StrongsCompositionLinks";
                DELETE FROM "unshackled-word"."StrongsCompositionChecks";
                INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source") VALUES (@Key, 'confirmed', 'primitive', 'human');
                """, new { Key = key }, transaction);

            var before = await connection.ExecuteScalarAsync<long>(CountRoot, transaction: transaction);
            var preview = await CompositionVocabWriteBack.RunAsync(connection, transaction, true, null, null, TestContext.Current.CancellationToken);

            (await connection.ExecuteScalarAsync<long>(CountRoot, transaction: transaction)).ShouldBe(before);
            Rows(preview, CompositionVocabWriteBack.InsertedList).ShouldContain(r => r.Key == key);

            var first = await CompositionVocabWriteBack.RunAsync(connection, transaction, false, null, null, TestContext.Current.CancellationToken);
            Rows(first, CompositionVocabWriteBack.InsertedList).ShouldContain(r => r.Key == key);

            (await connection.QuerySingleAsync<string>("""
                SELECT er."Origin" FROM "unshackled-word"."VocabEntryRoots" er WHERE er."MainStrongsKey" = @Key
                """, new { Key = key }, transaction)).ShouldBe("manual");
            (await connection.ExecuteScalarAsync<long>(CountRoot, transaction: transaction)).ShouldBe(before + 2);

            var second = await CompositionVocabWriteBack.RunAsync(connection, transaction, false, null, null, TestContext.Current.CancellationToken);

            second.Counts.GetValueOrDefault("inserted").ShouldBe(0);
            second.Counts.GetValueOrDefault("replaced").ShouldBe(0);
            (await connection.ExecuteScalarAsync<long>(CountRoot, transaction: transaction)).ShouldBe(before + 2);
        }
        finally
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task AManualRootIsNeverTouched_ADifferentRootIsOnlyReplacedByAHumanSet_AndAVocabSetIsNeverWrittenBack()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        try
        {
            var keys = (await connection.QueryAsync<string>(PrefixedKeys, transaction: transaction)).ToList();
            Assert.SkipWhen(keys.Count < 4, "The vocab roots are not imported.");

            // 0 manual root + human set, 1 prefill root + human set, 2 prefill root + ai set, 3 prefill root + vocab set; every set says "primitive", the roots have prefixes
            await connection.ExecuteAsync("""
                UPDATE "unshackled-word"."VocabStrongsRoots" SET "Origin" = 'manual' WHERE "StrongsKey" = @Manual;
                -- all sets, not only those of the test: the write-back walks every set and its report lists are capped
                DELETE FROM "unshackled-word"."StrongsCompositionLinks";
                DELETE FROM "unshackled-word"."StrongsCompositionChecks";
                INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source") VALUES
                    (@Manual, 'confirmed', 'primitive', 'human'), (@Human, 'confirmed', 'primitive', 'human'), (@Ai, 'confirmed', 'primitive', 'ai'), (@Vocab, 'confirmed', 'primitive', 'vocab');
                """, new { Keys = keys.ToArray(), Manual = keys[0], Human = keys[1], Ai = keys[2], Vocab = keys[3] }, transaction);

            var report = await CompositionVocabWriteBack.RunAsync(connection, transaction, false, null, null, TestContext.Current.CancellationToken);

            Rows(report, CompositionVocabWriteBack.ConflictList).Select(r => r.Key).ShouldBe([keys[0], keys[2]], ignoreOrder: true);
            Rows(report, CompositionVocabWriteBack.ReplacedList).Select(r => r.Key).ShouldBe([keys[1]]);
            report.Counts.GetValueOrDefault("fromVocab").ShouldBe(1);

            var roots = (await connection.QueryAsync<(string Key, string Origin, bool Simple)>("""
                SELECT er."MainStrongsKey", er."Origin", er."IsSimple" FROM "unshackled-word"."VocabEntryRoots" er WHERE er."MainStrongsKey" = ANY(@Keys)
                """, new { Keys = keys.ToArray() }, transaction)).ToDictionary(r => r.Key);

            roots[keys[0]].ShouldBe((keys[0], "manual", false));
            roots[keys[1]].ShouldBe((keys[1], "manual", true));
            roots[keys[2]].ShouldBe((keys[2], "prefill", false));
            roots[keys[3]].ShouldBe((keys[3], "prefill", false));

            (await connection.ExecuteScalarAsync<long>("""
                SELECT count(*) FROM "unshackled-word"."VocabEntryChanges" c JOIN "unshackled-word"."VocabEntryRoots" er ON er."VocabEntryId" = c."VocabEntryId"
                WHERE c."Kind" = 'root' AND er."MainStrongsKey" = @Key AND c."Before" IS NOT NULL
                """, new { Key = keys[1] }, transaction)).ShouldBe(1);
        }
        finally
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
    }

    private static List<CompositionVocabWriteBack.WriteBackRow> Rows(SeedStepReport report, string list) =>
        report.Lists[list].Items.Select(CompositionVocabWriteBack.ParseRow).OfType<CompositionVocabWriteBack.WriteBackRow>().ToList();
}
