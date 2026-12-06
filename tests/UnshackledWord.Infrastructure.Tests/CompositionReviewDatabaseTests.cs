using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Review;
using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0034.13: the review and editor SQL of <see cref="CompositionReviewRepository"/> against a real Postgres with the STEP lexicon (ἄδικος G0094, δίκαιος G1342, ἐπί G1909).
/// One rolled-back transaction per test. Set <c>UNSHACKLEDWORD_TEST_POSTGRES</c>, otherwise the tests are skipped.
/// </summary>
public class CompositionReviewDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, int, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();

        await connection.ExecuteAsync("""
            DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" IN ('G0094', 'G1342', 'G1911');
            DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" IN ('G0094', 'G1342', 'G1911');
            """, transaction: transaction);

        var userId = await connection.QueryFirstAsync<int>("""SELECT "Id" FROM "unshackled-word"."Users" ORDER BY "Id" LIMIT 1""", transaction: transaction);

        await test(connection, transaction, userId);

        transaction.Rollback();
    }

    private static Task CheckAsync(IDbConnection c, IDbTransaction t, string key, string status, string outcome, string source, int? runId = null) =>
        c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "AgentRunId")
            VALUES (@Key, @Status, @Outcome, @Source, @RunId)
            """, new { Key = key, Status = status, Outcome = outcome, Source = source, RunId = runId }, t);

    private static Task LinkAsync(IDbConnection c, IDbTransaction t, string parent, string status, short position, string? key, string? form, string kind, string source) =>
        c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Source")
            VALUES (@Parent, @Status, @Position, @Key, @Form, @Kind, @Source)
            """, new { Parent = parent, Status = status, Position = position, Key = key, Form = form, Kind = kind, Source = source }, t);

    [Fact]
    public async Task Confirm_MovesTheProposalOverTheConfirmedSet_AndItBecomesPublic()
    {
        await WithTransactionAsync(async (c, t, userId) =>
        {
            await CheckAsync(c, t, "G0094", "confirmed", "primitive", "text-parse");
            await CheckAsync(c, t, "G0094", "proposed", "links", "ai");
            await LinkAsync(c, t, "G0094", "proposed", 1, null, "ἀ-", "prefix", "ai");
            await LinkAsync(c, t, "G0094", "proposed", 2, "G1342", null, "stem", "ai");

            (await CompositionReviewRepository.ConfirmAsync(c, t, "G0094", userId, replaceHuman: false)).ShouldBe(CompositionMoveStatus.Confirmed);

            var entry = (await CompositionReviewRepository.ReadEntriesAsync(c, t, ["G0094"])).Single();
            entry.CheckOf("proposed").ShouldBeNull();
            entry.CheckOf("confirmed")!.Outcome.ShouldBe("links");
            entry.CheckOf("confirmed")!.UserId.ShouldBe(userId);
            entry.LinksOf("proposed").ShouldBeEmpty();
            entry.LinksOf("confirmed").Select(l => (l.Position, l.ComponentKey, l.ComponentForm, l.Kind)).ShouldBe([((short)1, null, "ἀ-", "prefix"), ((short)2, "G1342", null, "stem")]);

            // public: the summary read sees the confirmed set
            var set = await StrongsCompositionRepository.ReadConfirmedAsync(new TestDbReader(c, t), ["G0094"]);
            set.State.ShouldBe("links");
        });
    }

    [Fact]
    public async Task Confirm_OverAHumanSet_IsRefused_AndChangesNothing_UnlessReplaceHuman()
    {
        await WithTransactionAsync(async (c, t, userId) =>
        {
            await CheckAsync(c, t, "G0094", "confirmed", "primitive", "human");
            await CheckAsync(c, t, "G0094", "proposed", "links", "ai");
            await LinkAsync(c, t, "G0094", "proposed", 1, "G1342", null, "stem", "ai");

            (await CompositionReviewRepository.ConfirmAsync(c, t, "G0094", userId, replaceHuman: false)).ShouldBe(CompositionMoveStatus.HumanProtected);
            (await CompositionReviewRepository.ReadEntriesAsync(c, t, ["G0094"])).Single().CheckOf("confirmed")!.Source.ShouldBe("human");

            (await CompositionReviewRepository.ConfirmAsync(c, t, "G0094", userId, replaceHuman: true)).ShouldBe(CompositionMoveStatus.Confirmed);
            (await CompositionReviewRepository.ReadEntriesAsync(c, t, ["G0094"])).Single().CheckOf("confirmed")!.Source.ShouldBe("ai");
        });
    }

    [Fact]
    public async Task Confirm_WithoutAProposal_ReportsNoProposal()
    {
        await WithTransactionAsync(async (c, t, userId) =>
        {
            await CheckAsync(c, t, "G0094", "confirmed", "primitive", "text-parse");

            (await CompositionReviewRepository.ConfirmAsync(c, t, "G0094", userId, replaceHuman: false)).ShouldBe(CompositionMoveStatus.NoProposal);
        });
    }

    [Fact]
    public async Task Reject_DeletesOnlyTheProposal()
    {
        await WithTransactionAsync(async (c, t, _) =>
        {
            await CheckAsync(c, t, "G0094", "confirmed", "primitive", "text-parse");
            await CheckAsync(c, t, "G0094", "proposed", "links", "ai");
            await LinkAsync(c, t, "G0094", "proposed", 1, "G1342", null, "stem", "ai");

            (await CompositionReviewRepository.RejectAsync(c, t, "G0094")).ShouldBeTrue();
            (await CompositionReviewRepository.RejectAsync(c, t, "G0094")).ShouldBeFalse();

            var entry = (await CompositionReviewRepository.ReadEntriesAsync(c, t, ["G0094"])).Single();
            entry.CheckOf("proposed").ShouldBeNull();
            entry.LinksOf("proposed").ShouldBeEmpty();
            entry.CheckOf("confirmed")!.Outcome.ShouldBe("primitive");
        });
    }

    [Fact]
    public async Task SaveHuman_ReplacesBothSets_AndALaterAiWriteAndTextParseDoNotTouchIt()
    {
        await WithTransactionAsync(async (c, t, userId) =>
        {
            await CheckAsync(c, t, "G0094", "confirmed", "primitive", "ai");
            await CheckAsync(c, t, "G0094", "proposed", "links", "ai");
            await LinkAsync(c, t, "G0094", "proposed", 1, "G1342", null, "stem", "ai");

            var plan = new CompositionPlan("links", [new CompositionPlanPart(1, null, "ἀ-", "prefix", false), new CompositionPlanPart(2, "G1342", null, "stem", true)], "by hand");
            await CompositionReviewRepository.SaveHumanAsync(c, t, "G0094", plan, userId);

            var entry = (await CompositionReviewRepository.ReadEntriesAsync(c, t, ["G0094"])).Single();
            entry.CheckOf("proposed").ShouldBeNull();
            entry.CheckOf("confirmed")!.Source.ShouldBe("human");
            entry.CheckOf("confirmed")!.UserId.ShouldBe(userId);
            entry.CheckOf("confirmed")!.Note.ShouldBe("by hand");
            entry.LinksOf("confirmed").Select(l => (l.Position, l.ComponentKey, l.ComponentForm, l.Hedged, l.Source)).ShouldBe([((short)1, null, "ἀ-", false, "human"), ((short)2, "G1342", null, true, "human")]);
            entry.State.ShouldBe("links");

            // the text-parse merge protects the key (sources: StrongsCompositionMerge) and the AI selection never picks it again: both read these source columns
            (await c.QuerySingleAsync<int>("""SELECT count(*)::int FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = 'G0094' AND "Source" = 'human'""", transaction: t)).ShouldBe(1);
        });
    }

    [Fact]
    public async Task ConfirmedGraph_FollowsTheChain_AndEndsOnALoop()
    {
        await WithTransactionAsync(async (c, t, _) =>
        {
            await LinkAsync(c, t, "G1342", "confirmed", 1, "G0094", null, "derivedFrom", "text-parse");
            await LinkAsync(c, t, "G0094", "confirmed", 1, "G1342", null, "derivedFrom", "text-parse");
            await LinkAsync(c, t, "G1911", "proposed", 1, "G1909", null, "prefix", "ai");

            var graph = await CompositionReviewRepository.ReadConfirmedGraphAsync(c, t, ["G1342"]);

            graph.Keys.Order().ShouldBe(["G0094", "G1342"]);
            CompositionCycleCheck.FindCycle("G0094", ["G1342"], graph).ShouldBe(["G0094", "G1342", "G0094"]);
            (await CompositionReviewRepository.ReadConfirmedGraphAsync(c, t, ["G1911"])).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task ListProposed_FiltersByLanguageAndRun_AndPages()
    {
        await WithTransactionAsync(async (c, t, _) =>
        {
            await CheckAsync(c, t, "G0094", "proposed", "primitive", "ai");
            await CheckAsync(c, t, "G1342", "proposed", "primitive", "ai");
            await CheckAsync(c, t, "G1911", "confirmed", "primitive", "ai");

            var all = await CompositionReviewRepository.ListProposedKeysAsync(c, t, CompositionLanguage.Greek, null, 0, 1000);
            all.Keys.ShouldContain("G0094");
            all.Keys.ShouldContain("G1342");
            all.Keys.ShouldNotContain("G1911");

            var hebrew = await CompositionReviewRepository.ListProposedKeysAsync(c, t, CompositionLanguage.Hebrew, null, 0, 1000);
            hebrew.Keys.ShouldNotContain("G0094");

            var firstPage = await CompositionReviewRepository.ListProposedKeysAsync(c, t, CompositionLanguage.Greek, null, 0, 1);
            firstPage.Keys.Count.ShouldBe(1);
            firstPage.Total.ShouldBe(all.Total);
        });
    }

    [Fact]
    public async Task LexiconText_AnswersOneRow_WithTheStepTextAndNullsForAMissingDictionaryRow()
    {
        await WithTransactionAsync(async (c, t, _) =>
        {
            var found = await c.QuerySingleAsync<CompositionLexiconText>(CompositionReviewSql.LexiconText, new { Key = "G0094", BaseKey = "G0094" }, t);
            found.Lexicon.ShouldNotBeNullOrWhiteSpace();

            var missing = await c.QuerySingleAsync<CompositionLexiconText>(CompositionReviewSql.LexiconText, new { Key = "G9999X", BaseKey = (string?)null }, t);
            missing.Lexicon.ShouldBeNull();
            missing.Derivation.ShouldBeNull();
            missing.StrongsDef.ShouldBeNull();
            missing.KjvDef.ShouldBeNull();
        });
    }

    private sealed class TestDbReader(IDbConnection connection, IDbTransaction transaction) : IDbReader
    {
        public Task<T?> ReadFirstOrDefaultAsync<T>(string sql, object? param = null) => connection.QueryFirstOrDefaultAsync<T>(sql, param, transaction);

        public async Task<IEnumerable<T>> ReadAsListAsync<T>(string sql, object? param = null) => await connection.QueryAsync<T>(sql, param, transaction);

        public Task<T?> ExecuteScalarAsync<T>(string sql, object? param = null) => connection.ExecuteScalarAsync<T>(sql, param, transaction);

        public Task<List<T>> ReadMultipleAsListAsync<T>(string sql, object? param, Func<IMultiDbReader, Task<List<T>>> mappingFunc, CancellationToken token = default) =>
            throw new NotSupportedException();
    }
}
