using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.GrammarForms.Glosses;
using UnshackledWord.Infrastructure.GrammarForms.Glosses;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0037.7 against a database whose forms were rebuilt: the selection of λύω lists its codes with decoded labels, a run (stub model) writes proposed glosses
/// for every code and the rejected answers to the report, the next selection skips the glossed codes, and a confirmed or human gloss is never overwritten. Every row
/// the test writes belongs to its own run or test key and is removed at the end. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("FormGlossDb")]
public class FormGlossDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string LuoKey = "G3089 λύω";
    private const string TestKey = "G9999 τεστ";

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

    /// <summary>Answers every asked code with a gloss, except that V-AAI-3S gets an empty gloss both times (rejected), plus one extra code.</summary>
    private sealed class EchoModel : IAgentModelClient
    {
        public Task<AgentModelResult> CompleteAsync(AgentModelRequest request, CancellationToken token)
        {
            var json = request.PackageJson[request.PackageJson.IndexOf('{')..];
            using var document = System.Text.Json.JsonDocument.Parse(json);
            var forms = document.RootElement.GetProperty("forms").EnumerateArray().Select(f => f.GetProperty("code").GetString()!).ToList();
            var glosses = forms.Select(code => new { code, gloss = code == "V-AAI-3S" ? "" : $"Glosse {code}" }).ToList<object>();
            glosses.Add(new { code = "X-NOT-ASKED", gloss = "zu viel" });

            return Task.FromResult(new AgentModelResult { Json = System.Text.Json.JsonSerializer.Serialize(new { glosses }), InputTokens = 10, OutputTokens = 10, Model = "test" });
        }
    }

    [Fact]
    public async Task ARun_WritesProposedGlosses_ReportsRejections_SkipsGlossedCodes_AndNeverOverwritesConfirmed()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var repository = new FormGlossRepository(factory);
        var verbs = new FormGlossSelection("grc", "verb");
        var plan = (await repository.PlanAsync(verbs, 1, includeRejected: false, LuoKey, token)).SingleOrDefault();
        Assert.SkipWhen(plan is null || plan.Codes.All(c => c.Code != "V-AAI-3S"), "LemmaFormGroups has no λύω with an unglossed V-AAI-3S (run the forms rebuild).");

        plan!.Codes.Single(c => c.Code == "V-AAI-3S").Label.ShouldBe("Verb Aorist Aktiv Indikativ 3. Person Singular");
        plan.Codes.ShouldAllBe(c => c.Label.Length > 0 && c.Example.Length > 0);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        var userId = await connection.ExecuteScalarAsync<int>("""SELECT min("Id") FROM "unshackled-word"."Users" """);
        var runId = await connection.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."AgentRuns" ("CreatedByUserId", "AiUserId", "Profile", "Model", "PromptVersion", "BibleBookId", "FromHebRefId", "ToHebRefId", "Mode", "Status")
            VALUES (@UserId, @UserId, 'test', 'test', 'form-gloss-v1', @Selection, 1, 1, 'form-gloss', 'running')
            RETURNING "Id"
            """, new { UserId = userId, Selection = verbs.Encode() });

        try
        {
            var runs = Substitute.For<IAgentRunRepository>();
            var glosser = new FormGlosser(repository, runs, NullLogger<FormGlosser>.Instance);
            var profile = new AgentProfile { Name = "test", Kind = AgentProviderKinds.Ollama, BaseUrl = "http://localhost:11434", Model = "test" };
            var run = new AgentRunRecord { Id = runId, AiUserId = userId, Model = "test" };

            var result = await glosser.GlossAsync(new EchoModel(), profile, new AgentPrompt("form-gloss-v1", "form-gloss", "PREFIX"), run, plan, token);

            foreach (var item in result.Items.Where(i => !i.Proposed))
            {
                await repository.SetItemAsync(runId, item.LemmaKey, item.Code, item.Suffix, item.Reason!, token);
            }

            var report = await repository.GetReportAsync(runId, token);
            report.Proposed.ShouldBe(plan.Codes.Count - 1);
            report.Proposals.ShouldAllBe(p => p.LemmaKey == LuoKey && p.Gloss == "Glosse " + p.Code);
            report.Items.Select(i => (i.Code, i.Reason)).ShouldBe([("V-AAI-3S", FormGlossValidator.Empty), ("X-NOT-ASKED", FormGlossValidator.Extra)], ignoreOrder: true);

            // glossed codes and the rejected code are skipped; includeRejected asks the rejected one again
            (await repository.PlanAsync(verbs, 1, includeRejected: false, LuoKey, token)).ShouldBeEmpty();
            (await repository.PlanAsync(verbs, 1, includeRejected: true, LuoKey, token)).Single().Codes.Single().Code.ShouldBe("V-AAI-3S");

            // a confirmed or human gloss is never overwritten by a proposal; a proposed AI gloss is replaced
            await connection.ExecuteAsync("""
                INSERT INTO "unshackled-word"."LemmaFormGlosses" ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId")
                VALUES (@Key, 'V-AAI-3S', '', 'er/sie/es löste', 'confirmed', 'ai', @UserId)
                     , (@Key, 'V-PAI-1P', '', 'wir lösen', 'proposed', 'human', @UserId)
                     , (@Key, 'V-PAI-3S', '', 'er/sie/es lösen', 'proposed', 'ai', @UserId)
                """, new { Key = TestKey, UserId = userId });

            (await repository.UpsertProposalAsync(new FormGlossProposal(TestKey, "V-AAI-3S", "", "falsch", runId, userId), token)).ShouldBeFalse();
            (await repository.UpsertProposalAsync(new FormGlossProposal(TestKey, "V-PAI-1P", "", "falsch", runId, userId), token)).ShouldBeFalse();
            (await repository.UpsertProposalAsync(new FormGlossProposal(TestKey, "V-PAI-3S", "", "er/sie/es löst", runId, userId), token)).ShouldBeTrue();

            var stored = (await connection.QueryAsync<(string Code, string Gloss, string Status)>("""
                SELECT "Code", "Gloss", "Status" FROM "unshackled-word"."LemmaFormGlosses" WHERE "LemmaKey" = @Key ORDER BY "Code"
                """, new { Key = TestKey })).ToList();
            stored.ShouldBe([("V-AAI-3S", "er/sie/es löste", "confirmed"), ("V-PAI-1P", "wir lösen", "proposed"), ("V-PAI-3S", "er/sie/es löst", "proposed")]);
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."LemmaFormGlosses" WHERE "AgentRunId" = @RunId OR "LemmaKey" = @Key;
                DELETE FROM "unshackled-word"."AgentRuns" WHERE "Id" = @RunId;
                """, new { RunId = runId, Key = TestKey });
        }
    }
}
