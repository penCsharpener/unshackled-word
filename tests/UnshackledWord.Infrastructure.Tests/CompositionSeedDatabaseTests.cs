using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.Composition;
using UnshackledWord.Infrastructure.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0034.4 against a real Postgres: export of the confirmed and proposed composition rows to <c>composition/*.csv</c> plus the manifest part, import (round trip,
/// a second import changes nothing, a local <c>human</c> set is kept, a key outside the lexicon is imported and counted). Every test runs in one rolled-back
/// transaction and writes its files to a temp folder, never to <c>assets/seed</c>. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
public class CompositionSeedDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    // keys that no STEP lexicon has (the test db may hold real composition rows for other keys)
    private const string KeyLinks = "G99001";
    private const string KeyPrimitive = "G99002";
    private const string KeyHuman = "H99003";
    private const string KeyProposal = "G99004";

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, SeedLayout, CompositionSeedService, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var root = Path.Combine(Path.GetTempPath(), "composition-seed-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            using var transaction = connection.BeginTransaction();

            var fileService = new FileService();
            var settings = new DatabaseSeedSettings { SolutionAssetsPath = root, SolutionTempPath = root };
            var layout = new SeedLayout(fileService, settings, Path.Combine(root, "seed"));
            var service = new CompositionSeedService(Substitute.For<IDbConnectionFactory>(), fileService, new SeedManifestStore(fileService),
                Options.Create(new AppSettings { DatabaseSeeding = settings }), NullLogger<CompositionSeedService>.Instance);

            await test(connection, transaction, layout, service);

            transaction.Rollback();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static Task ExecAsync(IDbConnection c, IDbTransaction t, string sql, object? args = null) => c.ExecuteAsync(sql, args, t);

    private static Task AddCheckAsync(IDbConnection c, IDbTransaction t, string key, string outcome, string source, string status = "confirmed") =>
        ExecAsync(c, t, """
            INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "Note")
            VALUES (@key, @status, @outcome, @source, 'a note that is never exported')
            """, new { key, status, outcome, source });

    private static Task AddLinkAsync(IDbConnection c, IDbTransaction t, string parent, int position, string kind, string? componentKey, string? form, string source, string status = "confirmed", bool hedged = false) =>
        ExecAsync(c, t, """
            INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "Kind", "ComponentKey", "ComponentForm", "Hedged", "Source")
            VALUES (@parent, @status, @position, @kind, @componentKey, @form, @hedged, @source)
            """, new { parent, status, position = (short)position, kind, componentKey, form, hedged, source });

    /// <summary>Empties both tables inside the test transaction, so the test sees only its own rows.</summary>
    private static async Task ClearAsync(IDbConnection c, IDbTransaction t)
    {
        await ExecAsync(c, t, """DELETE FROM "unshackled-word"."StrongsCompositionLinks" """);
        await ExecAsync(c, t, """DELETE FROM "unshackled-word"."StrongsCompositionChecks" """);
    }

    private static async Task SeedRowsAsync(IDbConnection c, IDbTransaction t)
    {
        await AddCheckAsync(c, t, KeyLinks, "links", "text-parse");
        await AddLinkAsync(c, t, KeyLinks, 1, "prefix", "G1519", null, "text-parse");
        await AddLinkAsync(c, t, KeyLinks, 2, "stem", "G0071", null, "text-parse", hedged: true);
        await AddCheckAsync(c, t, KeyPrimitive, "primitive", "ai");
        await AddCheckAsync(c, t, KeyHuman, "links", "human");
        await AddLinkAsync(c, t, KeyHuman, 1, "prefix", null, "ἀ-", "human");
        await AddLinkAsync(c, t, KeyHuman, 2, "stem", "G1342", null, "human");
        // a key that only has a proposal (exported with Status proposed)
        await AddCheckAsync(c, t, KeyProposal, "links", "ai", status: "proposed");
        await AddLinkAsync(c, t, KeyProposal, 1, "stem", "G0071", null, "ai", status: "proposed", hedged: true);
    }

    private static async Task<(string Checks, string Links)> ReadFilesAsync(SeedLayout layout, CancellationToken token) =>
        (await File.ReadAllTextAsync(layout.Resolve(SeedLayout.CompositionChecksPath), token), await File.ReadAllTextAsync(layout.Resolve(SeedLayout.CompositionLinksPath), token));

    [Fact]
    public async Task Export_WritesSortedConfirmedAndProposedRows_AndTheManifestPart()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            await ClearAsync(c, t);
            await SeedRowsAsync(c, t);

            var report = await service.ExportAsync(c, t, layout, null, TestContext.Current.CancellationToken);

            var (checks, links) = await ReadFilesAsync(layout, TestContext.Current.CancellationToken);
            checks.ShouldBe("Key,Status,Outcome,Source\nG99001,confirmed,links,text-parse\nG99002,confirmed,primitive,ai\nG99004,proposed,links,ai\nH99003,confirmed,links,human\n");
            links.ShouldBe("Key,Status,Position,Kind,ComponentKey,ComponentForm,Hedged,Source\nG99001,confirmed,1,prefix,G1519,,0,text-parse\nG99001,confirmed,2,stem,G0071,,1,text-parse\n"
                + "G99004,proposed,1,stem,G0071,,1,ai\nH99003,confirmed,1,prefix,,ἀ-,0,human\nH99003,confirmed,2,stem,G1342,,0,human\n");
            report.Counts[CompositionSeed.ChecksCount].ShouldBe(4);
            report.Counts[CompositionSeed.LinksCount].ShouldBe(5);
            var manifest = await new SeedManifestStore(new FileService()).ReadAsync(layout.ManifestPath, TestContext.Current.CancellationToken);
            manifest!.Composition!.Rows.ShouldBe(9);
            manifest.Composition.Files.Select(f => f.Path).ShouldBe([SeedLayout.CompositionChecksPath, SeedLayout.CompositionLinksPath]);
        });
    }

    [Fact]
    public async Task RoundTrip_ExportEmptyImportExport_IsIdentical_AndASecondImportChangesNothing()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            await ClearAsync(c, t);
            await SeedRowsAsync(c, t);
            await service.ExportAsync(c, t, layout, null, token);
            var before = await ReadFilesAsync(layout, token);

            await ClearAsync(c, t);
            var first = await service.ImportAsync(c, t, layout, null, token);
            await service.ExportAsync(c, t, layout, null, token);
            var after = await ReadFilesAsync(layout, token);

            after.ShouldBe(before);
            first.Counts[CompositionSeed.Inserted].ShouldBe(3);
            first.Counts[CompositionSeed.ProposalsInserted].ShouldBe(1);
            first.Counts[CompositionSeed.Skipped].ShouldBe(0);

            var second = await service.ImportAsync(c, t, layout, null, token);
            second.Counts[CompositionSeed.Inserted].ShouldBe(0);
            second.Counts[CompositionSeed.Updated].ShouldBe(0);
            second.Counts[CompositionSeed.ProposalsInserted].ShouldBe(0);
            second.Counts[CompositionSeed.Unchanged].ShouldBe(4);
            await service.ExportAsync(c, t, layout, null, token);
            (await ReadFilesAsync(layout, token)).ShouldBe(before);
        });
    }

    [Fact]
    public async Task Import_KeepsALocalHumanSet_ReplacesANonHumanOne_AndKeepsTheLocalProposal()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            await ClearAsync(c, t);
            await SeedRowsAsync(c, t);
            await service.ExportAsync(c, t, layout, null, token);

            // local changes after the export: a text-parse set becomes a human one (kept against the file), the ai primitive check differs from the file (replaced),
            // the human set stays equal (unchanged)
            await ExecAsync(c, t, """UPDATE "unshackled-word"."StrongsCompositionLinks" SET "ComponentKey" = 'G0002' WHERE "ParentKey" = @k AND "Position" = 2 AND "Status" = 'confirmed'""", new { k = KeyLinks });
            await ExecAsync(c, t, """UPDATE "unshackled-word"."StrongsCompositionLinks" SET "Source" = 'human' WHERE "ParentKey" = @k AND "Status" = 'confirmed'""", new { k = KeyLinks });
            await ExecAsync(c, t, """UPDATE "unshackled-word"."StrongsCompositionChecks" SET "Source" = 'human' WHERE "Key" = @k AND "Status" = 'confirmed'""", new { k = KeyLinks });
            await ExecAsync(c, t, """UPDATE "unshackled-word"."StrongsCompositionChecks" SET "Outcome" = 'unknown' WHERE "Key" = @k AND "Status" = 'confirmed'""", new { k = KeyPrimitive });

            var report = await service.ImportAsync(c, t, layout, null, token);

            report.Counts[CompositionSeed.KeptHuman].ShouldBe(1);
            report.Counts[CompositionSeed.KeptHigher].ShouldBe(0);
            report.Counts[CompositionSeed.Updated].ShouldBe(1);
            report.Counts[CompositionSeed.Unchanged].ShouldBe(2); // the human set and the equal proposal
            (await c.QuerySingleAsync<string>("""SELECT "ComponentKey" FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @k AND "Position" = 2 AND "Status" = 'confirmed'""", new { k = KeyLinks }, t)).ShouldBe("G0002");
            (await c.QuerySingleAsync<string>("""SELECT "Outcome" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @k AND "Status" = 'confirmed'""", new { k = KeyPrimitive }, t)).ShouldBe("primitive");
            (await c.QuerySingleAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @k AND "Status" = 'proposed'""", new { k = KeyProposal }, t)).ShouldBe(1);
            (await c.QuerySingleAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @k AND "Status" = 'proposed'""", new { k = KeyProposal }, t)).ShouldBe(1);
        });
    }

    [Fact]
    public async Task Import_KeepsALocalAiSetAgainstALowerRankedSeedSet()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            await ClearAsync(c, t);
            await SeedRowsAsync(c, t);
            await service.ExportAsync(c, t, layout, null, token);

            // the seed set of KeyLinks is text-parse; locally it becomes a differing ai set (higher rank, kept)
            await ExecAsync(c, t, """UPDATE "unshackled-word"."StrongsCompositionLinks" SET "ComponentKey" = 'G0002', "Source" = 'ai' WHERE "ParentKey" = @k AND "Position" = 2 AND "Status" = 'confirmed'""", new { k = KeyLinks });

            var report = await service.ImportAsync(c, t, layout, null, token);

            report.Counts[CompositionSeed.KeptHigher].ShouldBe(1);
            report.Counts[CompositionSeed.KeptHuman].ShouldBe(0);
            (await c.QuerySingleAsync<string>("""SELECT "ComponentKey" FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @k AND "Position" = 2 AND "Status" = 'confirmed'""", new { k = KeyLinks }, t)).ShouldBe("G0002");
        });
    }

    [Fact]
    public async Task Import_CountsKeysOutsideTheLexicon_ButImportsThem()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            await ClearAsync(c, t);
            await SeedRowsAsync(c, t);
            await service.ExportAsync(c, t, layout, null, token);
            await ClearAsync(c, t);

            var report = await service.ImportAsync(c, t, layout, null, token);

            report.Counts[CompositionSeed.UnknownKeys].ShouldBe(4);
            (await c.QuerySingleAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Status" = 'confirmed'""", null, t)).ShouldBe(3);
        });
    }

    [Fact]
    public async Task Import_NeverLetsAProposalReplaceOrTouchALocalConfirmedSet_AndKeepsADifferingLocalProposal()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            await ClearAsync(c, t);
            await SeedRowsAsync(c, t);
            await service.ExportAsync(c, t, layout, null, token);

            // KeyProposal: the local proposal now differs (kept); KeyPrimitive: only a local proposal, the seed has a confirmed set (inserted, the proposal is discarded)
            await ExecAsync(c, t, """UPDATE "unshackled-word"."StrongsCompositionLinks" SET "ComponentKey" = 'G0002' WHERE "ParentKey" = @k AND "Status" = 'proposed'""", new { k = KeyProposal });
            await ClearKeyAsync(c, t, KeyPrimitive);
            await AddCheckAsync(c, t, KeyPrimitive, "links", "ai", status: "proposed");
            await AddLinkAsync(c, t, KeyPrimitive, 1, "stem", "G0071", null, "ai", status: "proposed");

            var report = await service.ImportAsync(c, t, layout, null, token);

            report.Counts[CompositionSeed.KeptLocalProposal].ShouldBe(1);
            report.Counts[CompositionSeed.ProposalsKept].ShouldBe(1);
            report.Counts[CompositionSeed.ProposalsInserted].ShouldBe(0);
            report.Counts[CompositionSeed.Inserted].ShouldBe(1);
            (await c.QuerySingleAsync<string>("""SELECT "ComponentKey" FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @k AND "Status" = 'proposed'""", new { k = KeyProposal }, t)).ShouldBe("G0002");
            (await c.QuerySingleAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @k AND "Status" = 'proposed'""", new { k = KeyPrimitive }, t)).ShouldBe(0);
            (await c.QuerySingleAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @k AND "Status" = 'proposed'""", new { k = KeyPrimitive }, t)).ShouldBe(0);
        });
    }

    [Fact]
    public async Task Import_ASeedProposalIsDropped_WhenAConfirmedSetExists_LocallyOrInTheSameSeed()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            await ClearAsync(c, t);
            // seed: KeyLinks has a confirmed set and a proposal; KeyProposal only a proposal
            await AddCheckAsync(c, t, KeyLinks, "links", "ai");
            await AddLinkAsync(c, t, KeyLinks, 1, "stem", "G0071", null, "ai");
            await AddCheckAsync(c, t, KeyLinks, "links", "ai", status: "proposed");
            await AddLinkAsync(c, t, KeyLinks, 1, "stem", "G0002", null, "ai", status: "proposed");
            await AddCheckAsync(c, t, KeyProposal, "links", "ai", status: "proposed");
            await AddLinkAsync(c, t, KeyProposal, 1, "stem", "G0071", null, "ai", status: "proposed");
            await service.ExportAsync(c, t, layout, null, token);

            // local: KeyLinks empty, KeyProposal has a confirmed human set
            await ClearAsync(c, t);
            await AddCheckAsync(c, t, KeyProposal, "links", "human");
            await AddLinkAsync(c, t, KeyProposal, 1, "stem", "G0003", null, "human");

            var report = await service.ImportAsync(c, t, layout, null, token);

            report.Counts[CompositionSeed.Inserted].ShouldBe(1);
            report.Counts[CompositionSeed.ProposalsInserted].ShouldBe(0);
            report.Counts[CompositionSeed.SkippedProposal].ShouldBe(2);
            report.Counts[CompositionSeed.ProposalsKept].ShouldBe(2);
            (await c.QuerySingleAsync<int>("""SELECT count(*) FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Status" = 'proposed'""", null, t)).ShouldBe(0);
            (await c.QuerySingleAsync<string>("""SELECT "ComponentKey" FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @k AND "Status" = 'confirmed'""", new { k = KeyProposal }, t)).ShouldBe("G0003");
        });
    }

    private static async Task ClearKeyAsync(IDbConnection c, IDbTransaction t, string key)
    {
        await ExecAsync(c, t, """DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @key""", new { key });
        await ExecAsync(c, t, """DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @key""", new { key });
    }

    [Fact]
    public async Task Import_WithoutFiles_IsSkippedAndAnEmptyFileSetImportsNothing()
    {
        await WithTransactionAsync(async (c, t, layout, service) =>
        {
            var token = TestContext.Current.CancellationToken;
            (await service.ImportAsync(c, t, layout, null, token)).Skipped.ShouldBeTrue();

            await ClearAsync(c, t);
            await service.ExportAsync(c, t, layout, null, token);
            var report = await service.ImportAsync(c, t, layout, null, token);

            report.Skipped.ShouldBeFalse();
            report.Counts.Values.ShouldAllBe(v => v == 0);
        });
    }
}
