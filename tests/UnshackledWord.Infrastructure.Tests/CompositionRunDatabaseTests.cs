using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.Infrastructure.Composition;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Persistence.Postgres.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0034.9: the proposal writes of the composition run and the whole <see cref="CompositionRunExecutor"/> with a stub model client (no provider call,
/// no cost; the tests clean up after themselves). Set <c>UNSHACKLEDWORD_TEST_POSTGRES</c>, otherwise the tests are skipped.
/// </summary>
[Collection("VocabDatabase")]
public class CompositionRunDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static string? ConnectionString => Environment.GetEnvironmentVariable(EnvVar);

    private static IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:PostgresConnection"] = ConnectionString,
        ["AgentMapping:Profiles:stub:Kind"] = "ollama",
        ["AgentMapping:Profiles:stub:BaseUrl"] = "http://localhost:11434",
        ["AgentMapping:Profiles:stub:Model"] = "stub-model",
    }).Build();

    private static AiKeyResolver KeylessResolver() => new(Substitute.For<IAiKeyRepository>(), AiKeyOptions.Disabled, new AiKeyCipher(AiKeyOptions.Disabled));

    private static async Task<int> NewRunAsync(NpgsqlConnection connection, AgentStoreRepository store, string mode = AgentModes.Composition)
    {
        var userId = await connection.QueryFirstAsync<int>("""SELECT "Id" FROM "unshackled-word"."Users" ORDER BY "Id" LIMIT 1""");

        return await store.CreateRunAsync(new AgentRunInsert { CreatedByUserId = userId, AiUserId = userId, Profile = "stub", Model = "stub-model", PromptVersion = "composition-greek-v1", BibleBookId = 2, FromRefId = 1, ToRefId = 1, Mode = mode, Status = AgentRunStatuses.Queued });
    }

    private static Task CleanAsync(NpgsqlConnection connection, params string[] keys) => connection.ExecuteAsync("""
        DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = ANY(@Keys);
        DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = ANY(@Keys);
        """, new { Keys = keys });

    [Fact]
    public async Task Write_ProposesRowsReplacesAnEarlierProposal_AndNeverTouchesConfirmedOrHumanRows()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");

        var factory = new PostgresDbConnectionFactory(Configuration(), NullLogger<PostgresDbConnectionFactory>.Instance);
        var repository = new CompositionRunRepository(factory);
        var store = new AgentStoreRepository(factory);
        using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var runId = await NewRunAsync(connection, store);
        string[] keys = ["G99001", "G99002", "G99003"];

        try
        {
            await CleanAsync(connection, keys);
            var plan = new CompositionPlan("links", [new CompositionPlanPart(1, null, "ἀ-", "prefix", false), new CompositionPlanPart(2, "G1342", null, "stem", true)], "privative");

            (await repository.WriteProposalAsync(runId, null, "G99001", plan, false, TestContext.Current.CancellationToken)).ShouldBe(CompositionWriteStatus.Written);
            (await repository.WriteProposalAsync(runId, null, "G99001", new CompositionPlan("primitive", [], null), true, TestContext.Current.CancellationToken)).ShouldBe(CompositionWriteStatus.Written);

            var rows = (await connection.QueryAsync<(string Status, string Outcome, string Source, int? RunId)>("""SELECT "Status", "Outcome", "Source", "AgentRunId" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = 'G99001'""")).ToList();
            rows.ShouldBe([("proposed", "primitive", "ai", runId)]);
            (await connection.QuerySingleAsync<int>("""SELECT count(*)::int FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = 'G99001'""")).ShouldBe(0);

            // a confirmed row stays; the proposal lives beside it only with the option
            await connection.ExecuteAsync("""INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source") VALUES ('G99002', 'confirmed', 'links', 'text-parse')""");
            (await repository.WriteProposalAsync(runId, null, "G99002", plan, false, TestContext.Current.CancellationToken)).ShouldBe(CompositionWriteStatus.Skipped);
            (await repository.WriteProposalAsync(runId, null, "G99002", plan, true, TestContext.Current.CancellationToken)).ShouldBe(CompositionWriteStatus.Written);
            (await connection.QueryAsync<string>("""SELECT "Status" || ':' || "Source" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = 'G99002' ORDER BY "Status" """)).ToList().ShouldBe(["confirmed:text-parse", "proposed:ai"]);

            // a human set blocks every write
            await connection.ExecuteAsync("""INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source") VALUES ('G99003', 'confirmed', 'primitive', 'human')""");
            (await repository.WriteProposalAsync(runId, null, "G99003", plan, true, TestContext.Current.CancellationToken)).ShouldBe(CompositionWriteStatus.Skipped);
            (await connection.QuerySingleAsync<int>("""SELECT count(*)::int FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = 'G99003'""")).ShouldBe(1);

            (await repository.GetProposedKeysAsync(runId, TestContext.Current.CancellationToken)).OrderBy(k => k).ToList().ShouldBe(["G99001", "G99002"]);

            // the report: rejected before flagged, the lemma from the lexicon when the key is known
            await repository.SetItemAsync(runId, "G0094", "flagged", "low", "unknown", TestContext.Current.CancellationToken);
            await repository.SetItemAsync(runId, "G99001", "rejected", "invented key", null, TestContext.Current.CancellationToken);
            var report = await repository.GetReportAsync(runId, TestContext.Current.CancellationToken);
            report.Rejected.ShouldBe(1);
            report.Flagged.ShouldBe(1);
            report.Items.Select(i => i.Key).ShouldBe(["G99001", "G0094"]);
            await repository.ClearItemAsync(runId, "G99001", TestContext.Current.CancellationToken);
            (await repository.GetReportAsync(runId, TestContext.Current.CancellationToken)).Items.Count.ShouldBe(1);
        }
        finally
        {
            await CleanAsync(connection, keys);
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."AgentRuns" WHERE "Id" = @Id""", new { Id = runId });
        }
    }

    /// <summary>Answers like a model by position in the batch: primitive, an invented key (then, asked again, unknown) and a low-confidence guess.</summary>
    private sealed class StubClient : IAgentModelClient, IAgentModelClientFactory
    {
        public int Calls { get; private set; }

        public IAgentModelClient Create(AgentProfile profile, AiCredential credential) => this;

        public Task<AgentModelResult> CompleteAsync(AgentModelRequest request, CancellationToken token)
        {
            Calls++;
            var message = request.PackageJson[request.PackageJson.IndexOf('{')..];
            using var package = JsonDocument.Parse(message);
            var answers = new List<object>();
            var index = 0;

            foreach (var entry in package.RootElement.GetProperty("entries").EnumerateArray())
            {
                var key = entry.GetProperty("key").GetString()!;
                var retry = entry.TryGetProperty("problem", out _);

                answers.Add((index++, retry) switch
                {
                    // the retry holds only the rejected entry, so its index is 0
                    (_, true) => new { key, outcome = "unknown", confidence = "high", note = "nothing known" },
                    (0, _) => new { key, outcome = "primitive", confidence = "high", note = "no derivation" },
                    (1, false) => new { key, outcome = "links", confidence = "high", note = "invented" },
                    _ => (object)new { key, outcome = "primitive", confidence = "low", note = "unsure" },
                });

                // the invented answer needs a part with a key outside the lexicon
                if (index == 2 && !retry)
                {
                    answers[^1] = new { key, outcome = "links", confidence = "high", parts = new[] { new { kind = "stem", key = "G99999", position = 1 } }, note = "invented" };
                }
            }

            return Task.FromResult(new AgentModelResult { Json = JsonSerializer.Serialize(new { answers }), InputTokens = 1000, OutputTokens = 100, Model = request.Model });
        }
    }

    [Fact]
    public async Task Executor_WithAStubModel_WritesProposalsRetriesInventedKeysFlagsLowAndStaysWithinTheLimit()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");

        var configuration = Configuration();
        var factory = new PostgresDbConnectionFactory(configuration, NullLogger<PostgresDbConnectionFactory>.Instance);
        var repository = new CompositionRunRepository(factory);
        var runs = new AgentRunRepository(factory);
        var store = new AgentStoreRepository(factory);
        var prompts = new AgentPromptProvider(AgentPromptProvider.ResolveDirectory(configuration));
        var service = new CompositionRunService(repository, runs, store, prompts, KeylessResolver(), UnshackledWord.Application.Features.RuntimeSettings.ProfileOnlyAgentRunCaps.Instance, configuration);
        var stub = new StubClient();
        var executor = new CompositionRunExecutor(repository, runs, stub, prompts, KeylessResolver(), configuration, NullLogger<CompositionRunExecutor>.Instance);

        using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var userId = await connection.QueryFirstAsync<int>("""SELECT "Id" FROM "unshackled-word"."Users" ORDER BY "Id" LIMIT 1""");

        // the first three unchecked, non-proper Greek entries of the dev database: ranks 1..n of the run order
        var data = await repository.LoadAsync(CompositionLanguage.Greek, TestContext.Current.CancellationToken);
        var chosen = CompositionBatchOrder.Select(data.Selectables, CompositionLanguage.Greek, 1, null, 3, false);
        chosen.Count.ShouldBe(3, "the dev database needs at least three unchecked Greek entries");
        var keys = chosen.Select(c => c.Entry.Key).ToArray();
        var runIds = new List<int>();

        try
        {
            var request = new StartCompositionRunRequest { Language = "greek", FromRank = chosen[0].Rank, ToRank = chosen[2].Rank, Profile = "stub", MaxCostUsd = 5 };
            var estimate = await service.EstimateAsync(request, token: TestContext.Current.CancellationToken);
            estimate.Estimate!.Entries.ShouldBe(3);
            estimate.Estimate.FromRank.ShouldBe(chosen[0].Rank);

            var created = await service.CreateRunAsync(request, userId, TestContext.Current.CancellationToken);
            created.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok, created.Error);
            runIds.Add(created.RunId);
            await executor.RunAsync(created.RunId, TestContext.Current.CancellationToken);

            var run = (await runs.GetRunAsync(created.RunId, TestContext.Current.CancellationToken))!;
            run.Mode.ShouldBe(AgentModes.Composition);
            run.Status.ShouldBe(AgentRunStatuses.Completed, run.StatusNote);
            stub.Calls.ShouldBe(2); // one batch, one retry of the invented key

            var checks = (await connection.QueryAsync<(string Key, string Status, string Outcome, string Source, int? RunId)>("""
                SELECT "Key", "Status", "Outcome", "Source", "AgentRunId" FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = ANY(@Keys)
                """, new { Keys = keys })).ToDictionary(c => c.Key);
            checks[keys[0]].ShouldBe((keys[0], "proposed", "primitive", "ai", created.RunId));
            checks[keys[1]].Outcome.ShouldBe("unknown");
            checks.ContainsKey(keys[2]).ShouldBeFalse(); // low confidence: flagged, nothing written
            checks.Values.ShouldAllBe(c => c.Status == "proposed");

            var report = await repository.GetReportAsync(created.RunId, TestContext.Current.CancellationToken);
            report.Flagged.ShouldBe(1);
            report.Items.Single().Key.ShouldBe(keys[2]);

            // a second selection of the same range finds only what is still unchecked
            (await service.EstimateAsync(request, token: TestContext.Current.CancellationToken)).Estimate!.Entries.ShouldBe(1);

            // a cap below the first batch stops the run before any call
            var capped = await service.CreateRunAsync(new StartCompositionRunRequest { Language = "greek", FromRank = chosen[2].Rank, ToRank = chosen[2].Rank, Profile = "stub", MaxTokens = 1 }, userId, TestContext.Current.CancellationToken);
            runIds.Add(capped.RunId);
            var calls = stub.Calls;
            await executor.RunAsync(capped.RunId, TestContext.Current.CancellationToken);
            (await runs.GetRunAsync(capped.RunId, TestContext.Current.CancellationToken))!.Status.ShouldBe(AgentRunStatuses.BudgetExceeded);
            stub.Calls.ShouldBe(calls);
        }
        finally
        {
            await CleanAsync(connection, keys);

            foreach (var id in runIds)
            {
                await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."AgentRuns" WHERE "Id" = @Id""", new { Id = id });
            }
        }
    }
}
