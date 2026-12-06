using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.StrongsGerman;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Infrastructure.StrongsGerman;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0036 against a real Postgres: <c>StrongsGermanTexts</c> repository (proposal upsert, approve, human edit, delete), the constraints of migration 0064 and the seed
/// (export of approved and proposed texts, round trip, a second import changes nothing, a proposal never replaces an approved text). Every test runs in one rolled-back
/// transaction and writes its files to a temp folder. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
public class StrongsGermanDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    // keys no STEP lexicon or dictionary has
    private const string LexKey = "H99001A";
    private const string DictKey = "G99002";

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, SeedLayout, StrongsGermanSeedService, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var root = Path.Combine(Path.GetTempPath(), "strongs-german-seed-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            using var transaction = connection.BeginTransaction();

            var fileService = new FileService();
            var settings = new DatabaseSeedSettings { SolutionAssetsPath = root, SolutionTempPath = root };
            var layout = new SeedLayout(fileService, settings, Path.Combine(root, "seed"));
            var service = new StrongsGermanSeedService(Substitute.For<IDbConnectionFactory>(), fileService, new SeedManifestStore(fileService),
                Options.Create(new AppSettings { DatabaseSeeding = settings }), NullLogger<StrongsGermanSeedService>.Instance);

            await ExecAsync(connection, transaction, """DELETE FROM "unshackled-word"."StrongsGermanTexts" """);
            await test(connection, transaction, layout, service);

            transaction.Rollback();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static Task ExecAsync(IDbConnection c, IDbTransaction t, string sql, object? args = null) => c.ExecuteAsync(sql, args, t);

    private static async Task<int> AnyUserIdAsync(IDbConnection c, IDbTransaction t)
    {
        var id = await c.ExecuteScalarAsync<int?>("""SELECT min(u."Id") FROM "unshackled-word"."Users" u""", null, t);
        Assert.SkipWhen(id is null, "The test database has no user.");

        return id!.Value;
    }

    private static async Task<List<(string Kind, string Status, string Text, string Source)>> RowsAsync(IDbConnection c, IDbTransaction t, string key) =>
        (await StrongsGermanTextRepository.ReadByKeysAsync(c, t, [key])).Select(r => (r.Kind, r.Status, r.Text, r.Source)).ToList();

    [Fact]
    public async Task Repository_ProposalApproveEditDelete()
    {
        await WithTransactionAsync(async (c, t, _, _) =>
        {
            var token = TestContext.Current.CancellationToken;
            var user = await AnyUserIdAsync(c, t);

            await StrongsGermanTextRepository.UpsertProposalAsync(c, t, new StrongsGermanTextProposal(LexKey, "lexicon", "erschaffen", "ai", new string('a', 64), "model-x"), token);
            await StrongsGermanTextRepository.UpsertProposalAsync(c, t, new StrongsGermanTextProposal(LexKey, "lexicon", "schaffen", "ai", null, "model-y"), token);
            (await RowsAsync(c, t, LexKey)).ShouldBe([("lexicon", "proposed", "schaffen", "ai")]);

            (await StrongsGermanTextRepository.ApproveAsync(c, t, LexKey, "lexicon", user, token)).ShouldBeTrue();
            (await RowsAsync(c, t, LexKey)).ShouldBe([("lexicon", "approved", "schaffen", "ai")]);
            (await StrongsGermanTextRepository.ApproveAsync(c, t, LexKey, "lexicon", user, token)).ShouldBeFalse();

            // a new proposal waits beside the approved text; approving it replaces the approved one
            await StrongsGermanTextRepository.UpsertProposalAsync(c, t, new StrongsGermanTextProposal(LexKey, "lexicon", "erschaffen", "ai", null), token);
            (await RowsAsync(c, t, LexKey)).Count.ShouldBe(2);
            (await StrongsGermanTextRepository.ApproveAsync(c, t, LexKey, "lexicon", user, token)).ShouldBeTrue();
            (await RowsAsync(c, t, LexKey)).ShouldBe([("lexicon", "approved", "erschaffen", "ai")]);

            // a human edit is approved at once and discards the proposal
            await StrongsGermanTextRepository.UpsertProposalAsync(c, t, new StrongsGermanTextProposal(LexKey, "lexicon", "machen", "ai", null), token);
            await StrongsGermanTextRepository.SaveHumanAsync(c, t, LexKey, "lexicon", "erschaffen, bilden", null, user, token);
            var row = (await StrongsGermanTextRepository.ReadByKeysAsync(c, t, [LexKey])).Single();
            (row.Status, row.Text, row.Source, row.UserId, row.Model).ShouldBe(("approved", "erschaffen, bilden", "human", (int?)user, (string?)null));

            await StrongsGermanTextRepository.UpsertProposalAsync(c, t, new StrongsGermanTextProposal(LexKey, "lexicon", "machen", "ai", null), token);
            (await StrongsGermanTextRepository.DeleteProposalAsync(c, t, LexKey, "lexicon", token)).ShouldBeTrue();
            (await StrongsGermanTextRepository.DeleteProposalAsync(c, t, LexKey, "lexicon", token)).ShouldBeFalse();
            (await RowsAsync(c, t, LexKey)).ShouldBe([("lexicon", "approved", "erschaffen, bilden", "human")]);
        });
    }

    [Fact]
    public async Task Constraints_RejectALetterOnADictionaryKey_AndAnEmptyText()
    {
        await WithTransactionAsync(async (c, t, _, _) =>
        {
            await ExecAsync(c, t, "SAVEPOINT s");
            await Should.ThrowAsync<PostgresException>(() => ExecAsync(c, t, """
                INSERT INTO "unshackled-word"."StrongsGermanTexts" ("Key", "Kind", "Status", "Text", "Source") VALUES ('G99002A', 'derivation', 'approved', 'x', 'ai')
                """));
            await ExecAsync(c, t, "ROLLBACK TO SAVEPOINT s");
            await Should.ThrowAsync<PostgresException>(() => ExecAsync(c, t, """
                INSERT INTO "unshackled-word"."StrongsGermanTexts" ("Key", "Kind", "Status", "Text", "Source") VALUES ('G99002', 'derivation', 'approved', ' ', 'ai')
                """));
            await ExecAsync(c, t, "ROLLBACK TO SAVEPOINT s");
        });
    }

    [Fact]
    public async Task Seed_RoundTrip_IsIdentical_ASecondImportChangesNothing_AndAProposalNeverReplacesAnApprovedText()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            await StrongsGermanTextRepository.UpsertProposalAsync(c, t, new StrongsGermanTextProposal(LexKey, "lexicon", "1) erschaffen\n1a) (Qal) formen", "ai", new string('b', 64), "m"), token);
            await StrongsGermanTextRepository.UpsertProposalAsync(c, t, new StrongsGermanTextProposal(DictKey, "strongsDef", "hineinführen", "ai", null), token);
            await ExecAsync(c, t, """
                UPDATE "unshackled-word"."StrongsGermanTexts" SET "Status" = 'approved' WHERE "Key" = @DictKey
                """, new { DictKey });

            var export = await service.ExportAsync(c, t, layout, null, token);
            export.Counts[StrongsGermanSeed.TextsCount].ShouldBe(2);
            var before = await File.ReadAllTextAsync(layout.Resolve(SeedLayout.StrongsGermanTextsPath), token);
            before.ShouldStartWith("Key,Kind,Status,Source,SourceHash,Text\nG99002,strongsDef,approved,ai,,hineinführen\nH99001A,lexicon,proposed,ai,");
            before.ShouldNotContain("\"m\"");
            var manifest = await new SeedManifestStore(new FileService()).ReadAsync(layout.ManifestPath, token);
            manifest!.StrongsGerman!.Rows.ShouldBe(2);

            await ExecAsync(c, t, """DELETE FROM "unshackled-word"."StrongsGermanTexts" """);
            var first = await service.ImportAsync(c, t, layout, null, token);
            first.Counts[StrongsGermanSeed.Inserted].ShouldBe(1);
            first.Counts[StrongsGermanSeed.ProposalsInserted].ShouldBe(1);
            first.Counts[StrongsGermanSeed.UnknownKeys].ShouldBe(2);
            await service.ExportAsync(c, t, layout, null, token);
            (await File.ReadAllTextAsync(layout.Resolve(SeedLayout.StrongsGermanTextsPath), token)).ShouldBe(before);

            var second = await service.ImportAsync(c, t, layout, null, token);
            second.Counts[StrongsGermanSeed.Unchanged].ShouldBe(2);
            second.Counts[StrongsGermanSeed.Inserted].ShouldBe(0);
            second.Counts[StrongsGermanSeed.ProposalsInserted].ShouldBe(0);

            // a local human text beats the ai seed text; the seed proposal is dropped beside an approved text
            var user = await AnyUserIdAsync(c, t);
            await StrongsGermanTextRepository.SaveHumanAsync(c, t, LexKey, "lexicon", "von Hand", null, user, token);
            await StrongsGermanTextRepository.SaveHumanAsync(c, t, DictKey, "strongsDef", "hineinbringen", null, user, token);
            var third = await service.ImportAsync(c, t, layout, null, token);
            third.Counts[StrongsGermanSeed.KeptHuman].ShouldBe(1);
            third.Counts[StrongsGermanSeed.SkippedProposal].ShouldBe(1);
            (await RowsAsync(c, t, LexKey)).ShouldBe([("lexicon", "approved", "von Hand", "human")]);
            (await RowsAsync(c, t, DictKey)).ShouldBe([("strongsDef", "approved", "hineinbringen", "human")]);
        });
    }
}
