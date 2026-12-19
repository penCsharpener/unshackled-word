using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Infrastructure.GrammarForms;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.GrammarForms;
using UnshackledWord.Infrastructure.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0037.8 against the database: anonymous readers get only confirmed glosses, maintainers also the proposed ones (never rejected), and the seed export of the
/// confirmed glosses plus import into an empty table restores them without touching proposals or newer human glosses. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("FormGlossDb")]
public class GrammarFormGlossesDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string LemmaKey = "G0000 testgloss";

    private sealed class TestFactory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection DbConnection { get; set; } = new NpgsqlConnection(connectionString);

        public Task BulkInsertAsync<T>(string tableName, string[] columns, ICollection<T> dataList, Action<IBinaryImporter, T> mapping, CancellationToken token = default) =>
            throw new NotSupportedException();

        public IDbConnection CreateDbConnection() => new NpgsqlConnection(connectionString);

        public async Task<IDbConnection> CreateDbConnectionAsync(CancellationToken token = default)
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(token);
            return connection;
        }

        public void Dispose() => DbConnection.Dispose();

        public ValueTask DisposeAsync()
        {
            DbConnection.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private const string Insert = """
                                  INSERT INTO "unshackled-word"."LemmaFormGlosses" ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source")
                                  VALUES (@LemmaKey, @Code, '', @Gloss, @Status, @Source)
                                  """;

    [Fact]
    public async Task Anonymous_sees_only_confirmed_glosses_maintainers_also_proposals()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        using var connection = await factory.CreateDbConnectionAsync(token);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition(Insert, new { LemmaKey, Code = "V-AAI-3S", Gloss = "er löste", Status = "confirmed", Source = "human" }, cancellationToken: token));
            await connection.ExecuteAsync(new CommandDefinition(Insert, new { LemmaKey, Code = "V-AAI-1S", Gloss = "ich löste", Status = "proposed", Source = "ai" }, cancellationToken: token));
            await connection.ExecuteAsync(new CommandDefinition(Insert, new { LemmaKey, Code = "V-AAI-2S", Gloss = "du löstest", Status = "rejected", Source = "ai" }, cancellationToken: token));

            var reads = new LemmaFormsReadRepository(factory);
            var anonymous = await reads.GetGlossesAsync(LemmaKey, false, token);
            anonymous.Select(g => (g.Code, g.Gloss, g.Status)).ShouldBe([("V-AAI-3S", "er löste", "confirmed")]);

            var maintainer = await reads.GetGlossesAsync(LemmaKey, true, token);
            maintainer.Select(g => g.Code).ShouldBe(["V-AAI-1S", "V-AAI-3S"], ignoreOrder: true);
        }
        finally
        {
            await connection.ExecuteAsync(new CommandDefinition("""DELETE FROM "unshackled-word"."LemmaFormGlosses" WHERE "LemmaKey" = @LemmaKey""", new { LemmaKey }, cancellationToken: token));
        }
    }

    [Fact]
    public async Task Seed_exports_confirmed_and_proposed_glosses_never_rejected_and_restores_them_without_overwriting_a_human_gloss()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var root = Path.Combine(Path.GetTempPath(), "grammar-glosses-seed-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var connection = await factory.CreateDbConnectionAsync(token);
            using var transaction = connection.BeginTransaction();
            await connection.ExecuteAsync(new CommandDefinition("""DELETE FROM "unshackled-word"."LemmaFormGlosses" """, null, transaction, cancellationToken: token));
            foreach (var (code, gloss, status, source) in new[]
                     {
                         ("V-AAI-3S", "er/sie/es löste", "confirmed", "human"), ("V-AAI-1S", "ich löste", "confirmed", "ai"), ("V-AAI-2S", "du löstest", "proposed", "ai"),
                         ("V-AAI-1P", "wir lösten", "rejected", "ai")
                     })
            {
                await connection.ExecuteAsync(new CommandDefinition(Insert, new { LemmaKey, Code = code, Gloss = gloss, Status = status, Source = source }, transaction, cancellationToken: token));
            }

            var fileService = new FileService();
            var settings = new DatabaseSeedSettings { SolutionAssetsPath = root, SolutionTempPath = root };
            var layout = new SeedLayout(fileService, settings, Path.Combine(root, "seed"));
            var seed = new GrammarFormGlossesSeedService(NSubstitute.Substitute.For<IDbConnectionFactory>(), fileService, new SeedManifestStore(fileService),
                Options.Create(new AppSettings { DatabaseSeeding = settings }), NullLogger<GrammarFormGlossesSeedService>.Instance);

            var export = await seed.ExportAsync(connection, transaction, layout, null, token);
            export.Counts[GrammarFormGlossesSeed.GlossesCount].ShouldBe(3);
            export.Counts[GrammarFormGlossesSeed.ConfirmedCount].ShouldBe(2);
            export.Counts[GrammarFormGlossesSeed.ProposedCount].ShouldBe(1);
            var lines = await seed.ReadFileAsync(layout, token);
            lines!.Select(l => l.Code).ShouldBe(["V-AAI-1S", "V-AAI-2S", "V-AAI-3S"], ignoreOrder: true);
            File.ReadLines(layout.Resolve(SeedLayout.GrammarFormGlossesPath)).First().ShouldBe("LemmaKey,Code,Suffix,Gloss,Status,Source");

            // empty table: the import restores the confirmed glosses with their source and the proposal as proposed/ai
            await connection.ExecuteAsync(new CommandDefinition("""DELETE FROM "unshackled-word"."LemmaFormGlosses" """, null, transaction, cancellationToken: token));
            var first = await seed.ImportAsync(connection, transaction, layout, null, token);
            first.Counts[GrammarFormGlossesSeed.Inserted].ShouldBe(3);
            var restored = await connection.QueryAsync<(string Code, string Gloss, string Status, string Source)>(new CommandDefinition(
                """SELECT "Code", "Gloss", "Status", "Source" FROM "unshackled-word"."LemmaFormGlosses" ORDER BY "Code" """, null, transaction, cancellationToken: token));
            restored.ToList().ShouldBe([("V-AAI-1S", "ich löste", "confirmed", "ai"), ("V-AAI-2S", "du löstest", "proposed", "ai"), ("V-AAI-3S", "er/sie/es löste", "confirmed", "human")]);

            // a local human gloss is never overwritten, a second import changes nothing
            await connection.ExecuteAsync(new CommandDefinition("""UPDATE "unshackled-word"."LemmaFormGlosses" SET "Gloss" = 'er löste' WHERE "Code" = 'V-AAI-3S'""", null, transaction, cancellationToken: token));
            var second = await seed.ImportAsync(connection, transaction, layout, null, token);
            second.Counts[GrammarFormGlossesSeed.Inserted].ShouldBe(0);
            second.Counts[GrammarFormGlossesSeed.Updated].ShouldBe(0);
            (await connection.ExecuteScalarAsync<string>(new CommandDefinition("""SELECT "Gloss" FROM "unshackled-word"."LemmaFormGlosses" WHERE "Code" = 'V-AAI-3S'""", null, transaction, cancellationToken: token))).ShouldBe("er löste");

            transaction.Rollback();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task A_proposed_seed_line_never_overwrites_a_confirmed_gloss_nor_revives_a_rejected_one_but_refreshes_a_proposal()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        using var connection = await factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync(new CommandDefinition("""DELETE FROM "unshackled-word"."LemmaFormGlosses" WHERE "LemmaKey" = @LemmaKey""", new { LemmaKey }, transaction, cancellationToken: token));
        foreach (var (code, gloss, status, source) in new[]
                 {
                     ("V-AAI-3S", "er löste", "confirmed", "human"), ("V-AAI-2S", "du löstest", "rejected", "ai"), ("V-AAI-1S", "ich löste alt", "proposed", "ai")
                 })
        {
            await connection.ExecuteAsync(new CommandDefinition(Insert, new { LemmaKey, Code = code, Gloss = gloss, Status = status, Source = source }, transaction, cancellationToken: token));
        }

        List<GrammarFormGlossSeedLine> lines =
        [
            new() { LemmaKey = LemmaKey, Code = "V-AAI-3S", Gloss = "er/sie/es löste", Status = "proposed" },
            new() { LemmaKey = LemmaKey, Code = "V-AAI-2S", Gloss = "du löstest neu", Status = "proposed" },
            new() { LemmaKey = LemmaKey, Code = "V-AAI-1S", Gloss = "ich löste", Status = "proposed" },
            new() { LemmaKey = LemmaKey, Code = "V-AAI-1P", Gloss = "wir lösten", Status = "proposed" }
        ];
        var report = await GrammarFormGlossesSeed.ImportAsync(connection, transaction, lines, null, token);
        report.Counts[GrammarFormGlossesSeed.Inserted].ShouldBe(1);
        report.Counts[GrammarFormGlossesSeed.Updated].ShouldBe(1);
        report.Counts[GrammarFormGlossesSeed.ProposedCount].ShouldBe(4);

        var rows = await connection.QueryAsync<(string Code, string Gloss, string Status, string Source)>(new CommandDefinition(
            """SELECT "Code", "Gloss", "Status", "Source" FROM "unshackled-word"."LemmaFormGlosses" WHERE "LemmaKey" = @LemmaKey ORDER BY "Code" """, new { LemmaKey }, transaction, cancellationToken: token));
        rows.ToList().ShouldBe(
        [
            ("V-AAI-1P", "wir lösten", "proposed", "ai"), ("V-AAI-1S", "ich löste", "proposed", "ai"), ("V-AAI-2S", "du löstest", "rejected", "ai"), ("V-AAI-3S", "er löste", "confirmed", "human")
        ]);

        transaction.Rollback();
    }
}
