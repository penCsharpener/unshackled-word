using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.FormFill;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Infrastructure.GrammarForms;
using UnshackledWord.Infrastructure.GrammarForms.FormFill;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0037.11 against a database whose forms were rebuilt: the selection of λύω lists empty slots of the indicative tables, a run (stub model) writes proposed AI
/// additions that never reach <c>LemmaForms</c>, null and rejected slots are in the report, and a confirmed addition is never touched. Rows the test writes belong to
/// its own run and are removed at the end. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("FormGlossDb")]
public class FormFillDatabaseTests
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

    /// <summary>First slot: a form; second: null; third: wrong letters (both calls); the others: null.</summary>
    private sealed class ScriptedModel : IAgentModelClient
    {
        public Task<AgentModelResult> CompleteAsync(AgentModelRequest request, CancellationToken token)
        {
            var json = request.PackageJson[request.PackageJson.IndexOf('{')..];
            using var document = System.Text.Json.JsonDocument.Parse(json);
            var codes = document.RootElement.GetProperty("slots").EnumerateArray().Select(s => s.GetProperty("code").GetString()!).ToList();
            var slots = codes.Select(code => new { code, form = code == "V-PAI-1S" ? "λύω" : code == "V-PAI-2S" ? "xyz" : (string?)null }).ToList();

            return Task.FromResult(new AgentModelResult { Json = System.Text.Json.JsonSerializer.Serialize(new { slots }), InputTokens = 10, OutputTokens = 10, Model = "test" });
        }
    }

    [Fact]
    public async Task ARun_WritesProposedAdditions_ReportsNullsAndRejections_AndNeverTouchesConfirmedOrLemmaForms()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var repository = new FormFillRepository(factory, new LemmaFormsReadRepository(factory), new GrammarFormAdditionRepository(factory, Substitute.For<IAdminLogRepository>()));
        var verbs = new FormGlossSelection("grc", "verb");
        FormFillTableFilter.TryParse("finite.indicative.*", out var filter, out _);
        var plan = (await repository.PlanAsync(verbs, filter, 1, includeRejected: false, LuoKey, token: token)).SingleOrDefault();
        Assert.SkipWhen(plan is null || plan.Slots.All(s => s.Code != "V-PAI-1S") || plan.Slots.All(s => s.Code != "V-PAI-2S"), "LemmaFormGroups has no λύω with an empty V-PAI-1S slot (run the forms rebuild).");

        plan!.Slots.ShouldAllBe(s => s.TableId.StartsWith("finite.indicative") && s.Label.Length > 0);
        plan.Attested.ShouldNotBeEmpty();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        var userId = await connection.ExecuteScalarAsync<int>("""SELECT min("Id") FROM "unshackled-word"."Users" """);
        var runId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."AgentRuns" ("CreatedByUserId", "AiUserId", "Profile", "Model", "PromptVersion", "BibleBookId", "FromHebRefId", "ToHebRefId", "Mode", "Status")
            VALUES (@UserId, @UserId, 'test', 'test', 'form-fill-v1', @Selection, 1, 1, 'form-fill', 'running')
            RETURNING "Id"
            """, new { UserId = userId, Selection = verbs.Encode() });
        var confirmedBefore = await connection.ExecuteScalarAsync<int>("""SELECT count(*)::int FROM "unshackled-word"."LemmaForms" WHERE "Corpus" = 'added'""");
        var addedBefore = await AddedFormIdsAsync(connection, [LuoKey]);

        try
        {
            await repository.SetTableFilterAsync(runId, filter, token);
            (await repository.GetTableFilterAsync(runId, token))!.Pattern.ShouldBe("finite.indicative.*");

            var filler = new FormFiller(repository, Substitute.For<IAgentRunRepository>(), NullLogger<FormFiller>.Instance);
            var profile = new AgentProfile { Name = "test", Kind = AgentProviderKinds.Ollama, BaseUrl = "http://localhost:11434", Model = "test" };
            var run = new AgentRunRecord { Id = runId, AiUserId = userId, Model = "test" };

            var result = await filler.FillAsync(new ScriptedModel(), profile, new AgentPrompt("form-fill-v1", "form-fill", "PREFIX"), run, plan, token);

            foreach (var item in result.Items.Where(i => !i.IsProposed))
            {
                await repository.SetItemAsync(runId, item.LemmaKey, item.Code, item.Kind, item.Form, item.Reason, token);
            }

            var report = await repository.GetReportAsync(runId, token);
            report.Proposed.ShouldBe(1);
            var proposal = report.Proposals.Single();
            (proposal.LemmaKey, proposal.Code, proposal.Form, proposal.Status).ShouldBe((LuoKey, "V-PAI-1S", "λύω", "proposed"));
            report.Items.Single(i => i.Kind == FormFillItemKind.Rejected).Code.ShouldBe("V-PAI-2S");
            report.Nulls.ShouldBe(plan.Slots.Count - 2);
            report.TableFilter.ShouldBe("finite.indicative.*");

            // a resume of this run does not ask the answered group again, although its null slots stay empty (a new run asks them)
            var handled = await repository.GetHandledGroupsAsync(runId, token);
            handled.ShouldBe([LuoKey]);
            (await repository.PlanAsync(verbs, filter, 1, includeRejected: false, LuoKey, handled, token)).ShouldBeEmpty();
            (await repository.PlanAsync(verbs, filter, 1, includeRejected: false, LuoKey, token: token)).Single().Slots.ShouldContain(s => s.Code == "V-PAI-2S");

            var stored = await connection.QuerySingleAsync<(string Status, string Origin, string Source)>("""
                SELECT "Status", "Origin", "Source" FROM "unshackled-word"."LemmaFormAdditions" WHERE "AgentRunId" = @RunId
                """, new { RunId = runId });
            stored.ShouldBe(("proposed", "ai", $"KI-Lauf {runId}"));

            // nothing public: no new LemmaForms row
            (await connection.ExecuteScalarAsync<int>("""SELECT count(*)::int FROM "unshackled-word"."LemmaForms" WHERE "Corpus" = 'added'""")).ShouldBe(confirmedBefore);

            // the proposal blocks its slot; a second proposal of the same form is refused and changes nothing
            (await repository.PlanAsync(verbs, filter, 1, includeRejected: false, LuoKey, token: token)).Single().Slots.ShouldNotContain(s => s.Code == "V-PAI-1S");
            var duplicate = GrammarFormAdditionRules.Check((await new LemmaFormsReadRepository(factory).FindGroupAsync(LuoKey, token))!, null, "V-PAI-1S", "", "λύω", out _);
            (await repository.AddProposalAsync(LuoKey, duplicate!, runId, userId, token)).ShouldBeFalse();

            // a confirmed addition is never touched
            await connection.ExecuteAsync("""UPDATE "unshackled-word"."LemmaFormAdditions" SET "Status" = 'confirmed', "Origin" = 'human' WHERE "AgentRunId" = @RunId""", new { RunId = runId });
            (await repository.AddProposalAsync(LuoKey, duplicate!, runId, userId, token)).ShouldBeFalse();
            (await connection.ExecuteScalarAsync<string>("""SELECT "Status" FROM "unshackled-word"."LemmaFormAdditions" WHERE "AgentRunId" = @RunId""", new { RunId = runId })).ShouldBe("confirmed");

            // a maintainer edit (confirmed/human, run id kept) counts as edited in the report
            var reviewed = await repository.GetReportAsync(runId, token);
            (reviewed.ReviewConfirmed, reviewed.ReviewEdited, reviewed.ReviewRejected).ShouldBe((0, 1, 0));
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."LemmaFormAdditions" WHERE "AgentRunId" = @RunId;
                DELETE FROM "unshackled-word"."AgentRuns" WHERE "Id" = @RunId;
                """, new { RunId = runId });
            await DeleteNewAddedFormsAsync(connection, [LuoKey], addedBefore);
        }
    }

    [Fact]
    public async Task ANewRun_SkipsSlotsAnsweredNone_ReAsksThemWithTheFlag_AndDoesNotCountGroupsLeftEmpty()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var repository = new FormFillRepository(factory, new LemmaFormsReadRepository(factory), new GrammarFormAdditionRepository(factory, Substitute.For<IAdminLogRepository>()));
        var verbs = new FormGlossSelection("grc", "verb");
        FormFillTableFilter.TryParse("finite.indicative.*", out var filter, out _);
        var first = (await repository.PlanAsync(verbs, filter, 1, includeRejected: false, token: token)).SingleOrDefault();
        Assert.SkipWhen(first is null || first.Slots.Count < 2, "LemmaFormGroups has no Greek verb with empty indicative slots (run the forms rebuild).");

        var key = first!.Group.LemmaKey;
        var codes = first.Slots.Select(s => s.Code).ToList();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        var userId = await connection.ExecuteScalarAsync<int>("""SELECT min("Id") FROM "unshackled-word"."Users" """);
        var runId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."AgentRuns" ("CreatedByUserId", "AiUserId", "Profile", "Model", "PromptVersion", "BibleBookId", "FromHebRefId", "ToHebRefId", "Mode", "Status")
            VALUES (@UserId, @UserId, 'test', 'test', 'form-fill-v1', @Selection, 1, 1, 'form-fill', 'completed')
            RETURNING "Id"
            """, new { UserId = userId, Selection = verbs.Encode() });
        var addedBefore = await AddedFormIdsAsync(connection, [key]);

        try
        {
            // an earlier run answered the first slot "no such form" and rejected the second: a new run skips the first, still asks the second
            await repository.SetItemAsync(runId, key, codes[0], FormFillItemKind.Null, null, null, token);
            await repository.SetItemAsync(runId, key, codes[1], FormFillItemKind.Rejected, "xyz", "test", token);

            var plain = (await repository.PlanAsync(verbs, filter, 1, includeRejected: false, key, token: token)).Single();
            plain.Slots.ShouldNotContain(s => s.Code == codes[0]);
            plain.Slots.ShouldContain(s => s.Code == codes[1]);
            plain.Slots.Count.ShouldBe(codes.Count - 1);

            // the re-ask flag asks it again
            var reAsked = (await repository.PlanAsync(verbs, filter, 1, includeRejected: true, key, token: token)).Single();
            reAsked.Slots.ShouldContain(s => s.Code == codes[0]);
            reAsked.Slots.Count.ShouldBe(codes.Count);

            // every slot answered null: the group is not planned and does not count towards the cap, the next group takes its place
            foreach (var code in codes)
            {
                await repository.SetItemAsync(runId, key, code, FormFillItemKind.Null, null, null, token);
            }

            (await repository.PlanAsync(verbs, filter, 1, includeRejected: false, key, token: token)).ShouldBeEmpty();
            (await repository.PlanAsync(verbs, filter, 1, includeRejected: true, key, token: token)).Single().Group.LemmaKey.ShouldBe(key);
            var next = await repository.PlanAsync(verbs, filter, 1, includeRejected: false, token: token);
            next.Count.ShouldBe(1);
            next.Single().Group.LemmaKey.ShouldNotBe(key);
        }
        finally
        {
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."AgentRuns" WHERE "Id" = @RunId""", new { RunId = runId });
            await DeleteNewAddedFormsAsync(connection, [key], addedBefore);
        }

        (await connection.ExecuteScalarAsync<int>("""SELECT count(*)::int FROM "unshackled-word"."LemmaFormFillRunItems" WHERE "AgentRunId" = @RunId""", new { RunId = runId })).ShouldBe(0);
    }

    private const string SelectAddedFormIds = """
        SELECT f."Id"
        FROM "unshackled-word"."LemmaForms" f
        JOIN "unshackled-word"."LemmaFormGroups" g ON g."Id" = f."GroupId"
        WHERE 1=1
            AND f."Corpus" = 'added'
            AND g."LemmaKey" = ANY(@Keys)
        """;

    /// <summary>The added <c>LemmaForms</c> rows of the groups before the test, so the cleanup removes only rows the test caused.</summary>
    private static async Task<int[]> AddedFormIdsAsync(NpgsqlConnection connection, string[] keys) =>
        (await connection.QueryAsync<int>(SelectAddedFormIds, new { Keys = keys })).ToArray();

    private static async Task DeleteNewAddedFormsAsync(NpgsqlConnection connection, string[] keys, int[] before)
    {
        var created = (await AddedFormIdsAsync(connection, keys)).Except(before).ToArray();

        if (created.Length > 0)
        {
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."LemmaForms" WHERE "Id" = ANY(@Ids)""", new { Ids = created });
        }
    }
}
