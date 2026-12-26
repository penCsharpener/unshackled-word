using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Infrastructure.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;
using UnshackledWord.Persistence.Postgres.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0041.8b against a real Postgres with the imported texts and speaker data: estimate, start, executor (scripted client only) and storage of
/// <c>speaker-tag</c>. Needs a database without own tags and items; it removes what it writes. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("speaker-database")]
public partial class SpeakerRunDatabaseTests : IAsyncLifetime
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Model = "speaker-run-test";

    private string? _connectionString;
    private int _userId;

    /// <summary>Answers every asked block with the first speaker of the task other than Jesus.</summary>
    private sealed class ScriptedModel : IAgentModelClient
    {
        public List<string> Requests { get; } = [];
        public Func<int, Task>? Before { get; set; }
        public int Calls => Requests.Count;

        public async Task<AgentModelResult> CompleteAsync(AgentModelRequest request, CancellationToken token)
        {
            Requests.Add(request.PackageJson);
            if (Before is not null)
            {
                await Before(Calls);
            }

            using var document = JsonDocument.Parse(request.PackageJson[request.PackageJson.IndexOf('{')..]);
            var tasks = document.RootElement.GetProperty("tasks").EnumerateArray().Select(task =>
            {
                var speaker = task.GetProperty("speakers").EnumerateArray().Select(s => s.GetProperty("key").GetString()!).First(k => k != "jesus");
                var ranges = task.GetProperty("answer").GetString()!.Split(',').Select(b => b.Split('-'))
                    .Select(b => new { from = int.Parse(b[0]), to = int.Parse(b[^1]), speaker, confidence = "high", reason = "r" });
                return new { id = task.GetProperty("id").GetString(), ranges };
            });

            return new AgentModelResult { Json = JsonSerializer.Serialize(new { tasks }), InputTokens = 100, OutputTokens = 10 };
        }
    }

    public async ValueTask InitializeAsync()
    {
        _connectionString = Environment.GetEnvironmentVariable(EnvVar);
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return;
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        var ready = await connection.ExecuteScalarAsync<bool>("""
            SELECT EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerSourceWords" WHERE "LxxRefId" = 43008041)
                AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerWordTags")
                AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerRunItems")
                AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."AgentRuns" WHERE "Mode" = 'speaker-tag')
            """);
        if (!ready)
        {
            _connectionString = null;
            return;
        }

        _userId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES ('speaker-run-db@example.org', 'speaker-run-db@example.org', 'speaker-run-db')
            ON CONFLICT DO NOTHING;
            SELECT "Id" FROM "unshackled-word"."Users" WHERE "Email" = 'speaker-run-db@example.org';
            """);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connectionString is null)
        {
            return;
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.ExecuteAsync("""
            DELETE FROM "unshackled-word"."SpeakerWordTags";
            DELETE FROM "unshackled-word"."SpeakerRunItems";
            DELETE FROM "unshackled-word"."SpeakerTagProposals" WHERE "UserId" = @UserId;
            DELETE FROM "unshackled-word"."SpeakerTagAudit" WHERE "UserId" = @UserId;
            DELETE FROM "unshackled-word"."AgentRuns" WHERE "Mode" = 'speaker-tag';
            """, new { UserId = _userId });
    }

    private sealed record Setup(ScriptedModel Client, SpeakerRunService Service, SpeakerRunExecutor Executor, AgentRunRepository Runs,
        PostgresDbConnectionFactory Factory, SpeakerRunRepository Repository);

    private Setup Build(Func<int, Task>? afterInsert = null)
    {
        Assert.SkipWhen(_connectionString is null, $"{EnvVar} is not set, or the database has no speaker data or own tags, items or runs.");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:PostgresConnection"] = _connectionString,
            ["AgentMapping:Profiles:test:Kind"] = "ollama",
            // never called: the client factory is a substitute
            ["AgentMapping:Profiles:test:BaseUrl"] = "http://127.0.0.1:1",
            ["AgentMapping:Profiles:test:Model"] = Model,
            ["AgentMapping:Profiles:test:Models:m:Tag"] = Model,
            ["AgentMapping:Profiles:test:Models:m:InputPricePerMillion"] = "1",
            ["AgentMapping:Profiles:test:Models:m:OutputPricePerMillion"] = "2",
            ["AgentMapping:Profiles:tiny:Kind"] = "ollama",
            ["AgentMapping:Profiles:tiny:BaseUrl"] = "http://127.0.0.1:1",
            ["AgentMapping:Profiles:tiny:Model"] = Model,
            ["AgentMapping:Profiles:tiny:MaxCostPerRun"] = "0.000001",
            ["AgentMapping:Profiles:tiny:Models:m:Tag"] = Model,
            ["AgentMapping:Profiles:tiny:Models:m:InputPricePerMillion"] = "1",
        }).Build();
        var factory = new PostgresDbConnectionFactory(configuration, NullLogger<PostgresDbConnectionFactory>.Instance);
        var client = new ScriptedModel();
        var clients = Substitute.For<IAgentModelClientFactory>();
        clients.Create(Arg.Any<AgentProfile>(), Arg.Any<AiCredential>()).Returns(client);
        var keys = Substitute.For<IAiKeyResolver>();
        keys.StatusAsync(Arg.Any<int>(), Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>()).Returns(AiKeyStatus.NotRequired);
        keys.ResolveAsync(Arg.Any<int?>(), Arg.Any<string?>(), Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>())
            .Returns(new AiKeyResolution(AiCredential.None, null));
        var caps = Substitute.For<IAgentRunCaps>();
        caps.MaxTokensAsync(Arg.Any<AgentProfile>(), Arg.Any<string>(), Arg.Any<long?>(), Arg.Any<CancellationToken>()).Returns(call => call.ArgAt<long?>(2));

        var repository = new SpeakerRunRepository(factory);
        var data = new SpeakerRunDataRepository(factory);
        var originals = new VerseMappingRepository(new DbReader(factory, NullLogger<DbReader>.Instance), factory);
        var loader = new SpeakerPackageLoader(data, originals, new SpeakerChapterRepository(factory));
        var runs = new AgentRunRepository(factory);
        var prompts = new AgentPromptProvider(AgentPromptProvider.ResolveDirectory(configuration));
        var store = new AgentStoreRepository(factory);
        var stored = Substitute.For<IAgentStoreRepository>();
        stored.CreateRunAsync(Arg.Any<AgentRunInsert>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            var id = await store.CreateRunAsync(call.Arg<AgentRunInsert>(), call.Arg<CancellationToken>());
            await (afterInsert?.Invoke(id) ?? Task.CompletedTask);
            return id;
        });
        var tagger = new SpeakerTagger(runs, NullLogger<SpeakerTagger>.Instance);

        return new Setup(client,
            new SpeakerRunService(repository, data, loader, runs, stored, prompts, keys, caps, configuration),
            new SpeakerRunExecutor(repository, tagger, loader, data, originals, runs, clients, prompts, keys, configuration,
                NullLogger<SpeakerRunExecutor>.Instance),
            runs, factory, repository);
    }

    private static StartSpeakerRunRequest Request(string selection = "gaps", int? book = 40, long? maxTokens = null, bool askAgain = false) =>
        new() { Selection = selection, BibleBookId = book, Profile = "test", WithoutCalibration = true, MaxTokens = maxTokens, AskAgain = askAgain };

    private async Task<int> StartAsync(Setup setup, StartSpeakerRunRequest request)
    {
        var created = await setup.Service.CreateRunAsync(request, _userId, TestContext.Current.CancellationToken);
        created.Outcome.ShouldBe(SpeakerRunOutcomeKind.Ok, created.Error);
        return created.RunId;
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        return (await connection.ExecuteScalarAsync<T>(sql))!;
    }

    private Task<int> ProposedRowsAsync() => ScalarAsync<int>("""SELECT count(*)::int4 FROM "unshackled-word"."SpeakerWordTags" WHERE "Status" = 'proposed'""");

    [Fact]
    public async Task The_estimate_needs_a_calibration_of_this_model_and_warns_above_a_cap()
    {
        var setup = Build();
        var token = TestContext.Current.CancellationToken;

        var estimate = (await setup.Service.EstimateAsync(Request(), token: token)).Estimate!;
        (estimate.Passages, estimate.Verses, estimate.Requests, estimate.CalibrationNeeded, estimate.ExceedsCap).ShouldBe((17, 20, 4, true, false));
        estimate.EstimatedCostUsd.ShouldNotBeNull();

        (await setup.Service.CreateRunAsync(new StartSpeakerRunRequest { Selection = "gaps", BibleBookId = 40, Profile = "test" }, _userId, token))
            .Error!.ShouldStartWith("calibrationNeeded");

        var tiny = Request();
        tiny.Profile = "tiny";
        var above = (await setup.Service.EstimateAsync(tiny, token: token)).Estimate!;
        above.ExceedsCap.ShouldBeTrue();
        above.Warnings.ShouldNotBeEmpty();

        var request = Request();
        request.Model = "another";
        var unpriced = (await setup.Service.EstimateAsync(request, token: token)).Estimate!;
        unpriced.EstimatedCostUsd.ShouldBeNull();
        unpriced.Warnings.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_start_that_breaks_off_after_the_insert_leaves_no_run_that_blocks_the_next()
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var gone = Build(_ => request.CancelAsync());

        // the browser leaves: the run is complete all the same
        var left = await gone.Service.CreateRunAsync(Request(), _userId, request.Token);
        left.Outcome.ShouldBe(SpeakerRunOutcomeKind.Ok);
        (await gone.Repository.GetPassagesAsync(left.RunId, TestContext.Current.CancellationToken)).Count.ShouldBe(17);
        await gone.Runs.SetRunStatusAsync(left.RunId, AgentRunStatuses.Cancelled, null, TestContext.Current.CancellationToken);

        var broken = 0;
        var failing = Build(async id =>
        {
            broken = id;
            await ScalarAsync<int?>($"""INSERT INTO "unshackled-word"."SpeakerTagRuns" ("AgentRunId", "Selection") VALUES ({id}, 'gaps')""");
        });
        await Should.ThrowAsync<PostgresException>(() => failing.Service.CreateRunAsync(Request(), _userId, TestContext.Current.CancellationToken));
        (await failing.Runs.GetRunStatusAsync(broken, TestContext.Current.CancellationToken)).ShouldBe(AgentRunStatuses.Failed);
        await StartAsync(Build(), Request());
    }

    [Fact]
    public async Task A_calibration_stores_no_tag_and_no_item_and_counts_for_its_model()
    {
        var setup = Build();
        var token = TestContext.Current.CancellationToken;
        var runId = await StartAsync(setup, Request("calibration", null));

        await setup.Executor.RunAsync(runId, token);

        var report = (await setup.Service.GetReportAsync(runId, token))!;
        (report.Passages, report.Answered, report.Calibration!.Words).ShouldBe((100, 100, 1268));
        report.Calibration.Speeches.ShouldBe(173);
        (await ScalarAsync<int>("""
            SELECT (SELECT count(*) FROM "unshackled-word"."SpeakerWordTags")::int4 + (SELECT count(*) FROM "unshackled-word"."SpeakerRunItems")::int4
            """)).ShouldBe(0);
        var estimate = (await setup.Service.EstimateAsync(Request(), token: token)).Estimate!;
        (estimate.Calibration!.RunId, estimate.CalibrationNeeded).ShouldBe((runId, !report.Calibration.Passed));
    }

    [Fact]
    public async Task No_package_of_the_calibration_names_the_speaker_of_an_asked_speech()
    {
        var setup = Build();
        var token = TestContext.Current.CancellationToken;
        var data = new SpeakerRunDataRepository(setup.Factory);
        var loader = new SpeakerPackageLoader(data, new VerseMappingRepository(new DbReader(setup.Factory, NullLogger<DbReader>.Instance), setup.Factory),
            new SpeakerChapterRepository(setup.Factory));
        var set = SpeakerCalibrationSet.Select(await setup.Repository.GetCalibrationDataAsync(token));
        set.Count.ShouldBe(100);

        foreach (var verse in set)
        {
            IReadOnlyList<SpeakerPackageVerse> own = [];
            var request = new SpeakerPackageRequest(verse.Passage, verses => SpeakerCalibrationSet.Withheld(own = verses, verse.Passage), verse.NamedSpeakerIds);
            var task = (await loader.LoadAsync([request], SpeakerRunSelections.Calibration, false, token)).Single()!;
            var withheld = SpeakerCalibrationSet.Withheld(own, verse.Passage);

            task.Speakers.Count(s => s.Named).ShouldBeGreaterThan(1);
            task.Words.Where(w => w.Value.Origin is not null).ShouldAllBe(w => w.Asked);
            // the word beside an asked speech of the same speaker shows [open]
            var words = own.SelectMany(v => v.Words).ToList();
            var first = words.IndexOf(words.First(w => w.StepWordId == task.AskedWords.First().Value.StepWordId));
            if (first > 0 && words[first - 1].SpeakerId == words[first].SpeakerId)
            {
                withheld.ShouldContain(SpeakerProposalRules.Ref(words[first - 1]));
            }
        }
    }

    [Fact]
    public async Task A_run_stores_proposals_that_the_reader_ignores_and_asking_again_supersedes_them()
    {
        var setup = Build();
        var token = TestContext.Current.CancellationToken;
        var open = new SpeakerOpenRepository(setup.Factory);
        var openBefore = (await open.GetOpenWordsAsync(40, token)).Count;

        var first = await StartAsync(setup, Request());
        (await setup.Service.CreateRunAsync(Request(), _userId, token)).Outcome.ShouldBe(SpeakerRunOutcomeKind.Conflict);
        await setup.Executor.RunAsync(first, token);

        var rows = await ProposedRowsAsync();
        rows.ShouldBeGreaterThan(0);
        (await open.GetOpenWordsAsync(40, token)).Count.ShouldBe(openBefore);
        (await open.GetTagsAsync(40, token)).ShouldBeEmpty();
        (await setup.Service.CreateRunAsync(Request(), _userId, token)).Outcome.ShouldBe(SpeakerRunOutcomeKind.NotFound);

        var second = await StartAsync(setup, Request(askAgain: true));
        await setup.Executor.RunAsync(second, token);

        (await ProposedRowsAsync()).ShouldBe(rows);
        (await ScalarAsync<int>($"""SELECT count(*)::int4 FROM "unshackled-word"."SpeakerRunItems" WHERE "State" = 'pending' AND "AgentRunId" = {first}""")).ShouldBe(0);
        var report = (await setup.Service.GetReportAsync(second, token))!;
        (report.Review.Pending, report.Answered).ShouldBe((report.Proposed, 17));
    }

    [Fact]
    public async Task A_word_confirmed_during_the_call_keeps_the_persons_tag()
    {
        var setup = Build();
        var token = TestContext.Current.CancellationToken;
        var runId = await StartAsync(setup, Request());
        setup.Client.Before = async call =>
        {
            if (call == 1)
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.ExecuteAsync("""
                    INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source")
                    SELECT s."LxxRefId", s."Position", s."Occurrence", 'confirmed', NULL, '00000000', 'human'
                    FROM "unshackled-word"."SpeakerSourceWords" s
                    WHERE s."SpeakerId" IS NULL AND s."LxxRefId" BETWEEN 40000000 AND 40999999
                    ORDER BY s."LxxRefId", s."Position"
                    LIMIT 1
                    """);
            }
        };

        await setup.Executor.RunAsync(runId, token);

        (await ScalarAsync<int>("""
            SELECT count(*)::int4 FROM "unshackled-word"."SpeakerWordTags" c
                JOIN "unshackled-word"."SpeakerWordTags" p USING ("LxxRefId", "Position", "Occurrence")
            WHERE c."Status" = 'confirmed' AND p."Status" = 'proposed'
            """)).ShouldBe(0);
    }

    [Fact]
    public async Task A_cap_and_a_cancel_stop_before_the_next_request_and_a_resume_asks_the_rest_only()
    {
        var setup = Build();
        var token = TestContext.Current.CancellationToken;
        var capped = await StartAsync(setup, Request(maxTokens: 100));
        await setup.Executor.RunAsync(capped, token);
        ((await setup.Runs.GetRunAsync(capped, token))!.Status, setup.Client.Calls).ShouldBe((AgentRunStatuses.BudgetExceeded, 0));

        setup.Client.Before = async call =>
        {
            if (call == 1)
            {
                await setup.Runs.SetRunStatusAsync(capped, AgentRunStatuses.Cancelled, "cancel", token);
            }
        };
        await setup.Runs.SetCapsAsync(capped, 1_000_000, null, token);
        await setup.Runs.SetRunStatusAsync(capped, AgentRunStatuses.Queued, null, token);
        await setup.Executor.RunAsync(capped, token);
        (setup.Client.Calls, (await setup.Runs.GetRunAsync(capped, token))!.Status).ShouldBe((1, AgentRunStatuses.Cancelled));
        var answered = (await setup.Service.GetReportAsync(capped, token))!.Answered;
        answered.ShouldBeInRange(1, 16);

        await setup.Runs.SetRunStatusAsync(capped, AgentRunStatuses.Queued, null, token);
        await setup.Executor.RunAsync(capped, token);

        (await setup.Service.GetReportAsync(capped, token))!.Answered.ShouldBe(17);
        setup.Client.Requests.Sum(r => r.Split("\"id\":").Length - 1).ShouldBe(17);
    }

    [Fact]
    public async Task Three_failed_calls_in_a_row_stop_the_run()
    {
        var setup = Build();
        var token = TestContext.Current.CancellationToken;
        var runId = await StartAsync(setup, Request(book: null));
        setup.Client.Before = _ => throw new AgentModelException(AgentModelErrorKind.Transient, "down");

        await setup.Executor.RunAsync(runId, token);

        setup.Client.Calls.ShouldBe(3);
        (await setup.Runs.GetRunAsync(runId, token))!.Status.ShouldBe(AgentRunStatuses.Failed);
        var report = (await setup.Service.GetReportAsync(runId, token))!;
        (report.Answered, report.Failed).ShouldBe((0, report.Items.Count(i => i.Kind == "failed")));
    }
}
