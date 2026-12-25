using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Infrastructure.Seed.Speakers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0041.2 against a real Postgres: the upsert keeps ids, a second import changes nothing, removed names are only reported. Every test runs in one
/// rolled-back transaction with keys no seed uses. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("speaker-database")]
public class SpeakerSeedDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."SpeakerSourceWords" """, transaction: transaction);
        await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."SpeakerSourceNames" """, transaction: transaction);
        await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."Speakers" """, transaction: transaction);

        await test(connection, transaction);

        transaction.Rollback();
    }

    private static SpeakerSeedLine Speaker(string key, int? rank, string? name = null) => new() { Key = key, NameDe = name ?? key, NameEn = key, ColorRank = rank };

    private static SpeakerSourceNameSeedLine Name(string sourceName, string key) => new() { SourceName = sourceName, Key = key };

    private static async Task<Dictionary<string, int>> IdsAsync(IDbConnection c, IDbTransaction t) =>
        (await c.QueryAsync<(string Key, int Id)>("""SELECT "Key", "Id" FROM "unshackled-word"."Speakers" """, transaction: t)).ToDictionary(x => x.Key, x => x.Id);

    [Fact]
    public Task A_second_import_changes_nothing() => WithTransactionAsync(async (c, t) =>
    {
        SpeakerSeedLine[] speakers = [Speaker("test-jesus", null), Speaker("test-a", 0)];
        SpeakerSourceNameSeedLine[] names = [Name("Test Jesus", "test-jesus"), Name("Test A", "test-a"), Name("Test A (old)", "test-a")];
        var token = TestContext.Current.CancellationToken;

        var first = await SpeakerSeed.ImportAsync(c, t, speakers, names, token);
        var ids = await IdsAsync(c, t);
        var second = await SpeakerSeed.ImportAsync(c, t, speakers, names, token);

        first.Counts[SpeakerSeed.SpeakersInserted].ShouldBe(2);
        first.Counts[SpeakerSeed.SourceNamesInserted].ShouldBe(3);
        second.Counts.Values.ShouldAllBe(v => v == 0);
        (await IdsAsync(c, t)).ShouldBe(ids, ignoreOrder: true);
    });

    [Fact]
    public Task Changes_keep_the_ids_and_removed_names_stay() => WithTransactionAsync(async (c, t) =>
    {
        var token = TestContext.Current.CancellationToken;
        await SpeakerSeed.ImportAsync(c, t, [Speaker("test-a", 0), Speaker("test-b", 1), Speaker("test-gone", 2)],
            [Name("Test A", "test-a"), Name("Test B", "test-b"), Name("Test Gone", "test-gone")], token);
        var ids = await IdsAsync(c, t);

        // ranks swapped, a name corrected, one speaker and its source name no longer in the files
        var report = await SpeakerSeed.ImportAsync(c, t, [Speaker("test-a", 2, "Neu"), Speaker("test-b", 0)],
            [Name("Test A", "test-b"), Name("Test B", "test-b")], token);
        await c.ExecuteAsync("SET CONSTRAINTS ALL IMMEDIATE", transaction: t);

        report.Counts[SpeakerSeed.SpeakersUpdated].ShouldBe(2);
        report.Counts[SpeakerSeed.SourceNamesUpdated].ShouldBe(1);
        report.Lists[SpeakerSeed.SpeakersNotInFile].Items.ShouldBe(["test-gone"]);
        report.Lists[SpeakerSeed.SourceNamesNotInFile].Items.ShouldBe(["Test Gone"]);
        (await IdsAsync(c, t)).ShouldBe(ids, ignoreOrder: true);
    });
}
