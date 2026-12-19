using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.Models.Grammar;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Infrastructure.GrammarForms;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.GrammarForms;
using UnshackledWord.Infrastructure.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0037.6b against a database whose forms were rebuilt: an added form (λύομεν, V-PAI-1P for λύω) is copied into <c>LemmaForms</c> as <c>added</c>, survives
/// the replace of its group, an attested form (λύει, V-PAI-3S) is counted, and the seed export plus import into an empty table restores it. Every write runs in one
/// rolled-back transaction and writes its files to a temp folder. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
public class GrammarFormAdditionsDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string LuoKey = "G3089 λύω";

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

    private static Task<List<(string Corpus, int Occurrences)>> AddedRowsAsync(IDbConnection c, IDbTransaction t, string form) =>
        c.QueryAsync<(string, int)>("""
                                    SELECT f."Corpus", f."Occurrences"
                                    FROM "unshackled-word"."LemmaForms" f
                                        JOIN "unshackled-word"."LemmaFormGroups" g ON g."Id" = f."GroupId"
                                    WHERE 1=1
                                        AND g."LemmaKey" = @LemmaKey
                                        AND f."Form" = @Form
                                    """, new { LemmaKey = LuoKey, Form = form }, t).ContinueWith(r => r.Result.ToList());

    [Fact]
    public async Task AddedForm_SurvivesTheRebuild_IsRefusedWhenAttested_AndRoundTripsThroughTheSeed()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var reads = new LemmaFormsReadRepository(factory);
        var group = await reads.FindGroupAsync(LuoKey, token);
        Assert.SkipWhen(group is null, "LemmaFormGroups has no λύω (run the forms rebuild).");

        // λύει V-PAI-3S is attested in the NT: the service refuses it with the count (the repository reads outside the transaction, nothing is written)
        var additions = new GrammarFormAdditionRepository(factory, NSubstitute.Substitute.For<IAdminLogRepository>());
        var service = new GrammarFormAdditionService(additions, reads);
        var attested = await service.AddAsync(LuoKey, null, "V-PAI-3S", null, "λύει", null, 1, null, token);
        attested.Outcome.ShouldBe(GrammarFormAdditionOutcome.Attested);
        attested.Message.ShouldStartWith("belegt (");
        TestContext.Current.SendDiagnosticMessage($"λύει V-PAI-3S: {attested.Message}");

        var root = Path.Combine(Path.GetTempPath(), "grammar-additions-seed-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var connection = await factory.CreateDbConnectionAsync(token);
            using var transaction = connection.BeginTransaction();
            await connection.ExecuteAsync(new CommandDefinition("""DELETE FROM "unshackled-word"."LemmaFormAdditions" """, null, transaction, cancellationToken: token));
            await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, null, token);

            // add λύομεν
            var candidate = GrammarFormAdditionRules.Check(group!, null, "V-PAI-1P", null, "λύομεν", out var error);
            error.ShouldBeNull();
            (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT count(*)::int4 FROM "unshackled-word"."LemmaForms" f
                WHERE f."GroupId" = @Id AND f."Code" = 'V-PAI-1P' AND f."FormKey" = 'λύομεν' AND f."Corpus" <> 'added'
                """, new { group!.Id }, transaction, cancellationToken: token))).ShouldBe(0, "λύομεν must not be attested for this test");
            await GrammarFormAdditionRepository.InsertAsync(connection, transaction, LuoKey, candidate!, "Standardparadigma der Grammatiken", null, token);
            (await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, [LuoKey], token)).ShouldBe(1);
            (await AddedRowsAsync(connection, transaction, "λύομεν")).ShouldBe([(LemmaFormCorpus.Added, 0)]);

            // rebuild of the group (same insert path as the full rebuild): the added row is copied in again
            var forms = new GrammarFormsRepository(factory);
            var candidates = GrammarFormsRebuildService.StrongsCandidates(["G3089"]);
            var sources = (await forms.GetGreekNtFormsAsync(candidates, token)).Concat(await forms.GetGreekLxxFormsAsync(candidates, token));
            var lexicon = (await forms.GetGreekLexiconAsync(candidates, token)).ToDictionary(e => e.Strongs, StringComparer.Ordinal);
            await GrammarFormsRepository.ReplaceGreekGroupsAsync(connection, transaction, ["G3089"], GreekFormsBuilder.Build(sources, GreekMorphologyDecoder.Decode, lexicon), token);
            (await AddedRowsAsync(connection, transaction, "λύομεν")).ShouldBe([(LemmaFormCorpus.Added, 0)]);

            // export, empty the table, import: λύομεν is back, also in LemmaForms; a second import changes nothing
            var fileService = new FileService();
            var settings = new DatabaseSeedSettings { SolutionAssetsPath = root, SolutionTempPath = root };
            var layout = new SeedLayout(fileService, settings, Path.Combine(root, "seed"));
            var seed = new GrammarFormAdditionsSeedService(NSubstitute.Substitute.For<IDbConnectionFactory>(), fileService, new SeedManifestStore(fileService),
                Options.Create(new AppSettings { DatabaseSeeding = settings }), NullLogger<GrammarFormAdditionsSeedService>.Instance);

            var export = await seed.ExportAsync(connection, transaction, layout, null, token);
            export.Counts[GrammarFormAdditionsSeed.AdditionsCount].ShouldBe(1);
            (await File.ReadAllTextAsync(layout.Resolve(SeedLayout.GrammarFormAdditionsPath), token)).ShouldContain("G3089 λύω,G3089,V-PAI-1P,,λύομεν,λύομεν,Standardparadigma der Grammatiken");

            await connection.ExecuteAsync(new CommandDefinition("""DELETE FROM "unshackled-word"."LemmaFormAdditions" """, null, transaction, cancellationToken: token));
            await GrammarFormAdditionStore.RefreshAddedRowsAsync(connection, transaction, null, token);
            (await AddedRowsAsync(connection, transaction, "λύομεν")).ShouldBeEmpty();

            var import = await seed.ImportAsync(connection, transaction, layout, null, token);
            import.Counts[GrammarFormAdditionsSeed.Inserted].ShouldBe(1);
            import.Counts[GrammarFormAdditionsSeed.AddedRows].ShouldBe(1);
            (await AddedRowsAsync(connection, transaction, "λύομεν")).ShouldBe([(LemmaFormCorpus.Added, 0)]);
            (await connection.ExecuteScalarAsync<int?>(new CommandDefinition("""SELECT min(a."UserId") FROM "unshackled-word"."LemmaFormAdditions" a""", null, transaction,
                cancellationToken: token))).ShouldBeNull();

            var again = await seed.ImportAsync(connection, transaction, layout, null, token);
            again.Counts[GrammarFormAdditionsSeed.Inserted].ShouldBe(0);
            again.Counts[GrammarFormAdditionsSeed.Updated].ShouldBe(0);
            again.Counts[GrammarFormAdditionsSeed.Unchanged].ShouldBe(1);

            transaction.Rollback();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task LemmaFormsKey_SeparatesSuffixes()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var definition = await connection.ExecuteScalarAsync<string>("""
            SELECT pg_get_constraintdef(c.oid) FROM pg_constraint c WHERE c.conname = 'LemmaForms_UQ'
            """);

        definition.ShouldBe("""UNIQUE NULLS NOT DISTINCT ("GroupId", "Strongs", "Corpus", "Status", "Code", "Suffix", "FormKey")""");
    }
}
