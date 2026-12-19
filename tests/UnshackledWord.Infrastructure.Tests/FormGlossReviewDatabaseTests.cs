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
/// Roadmap 0037.7f: review list (lemma and status filter, counts, decoded label of a real group) and confirm / edit / reject of one gloss; a rejected AI gloss
/// is not asked again unless requested. Roadmap 0037.7 against a database whose forms were rebuilt: the selection of λύω lists its codes with decoded labels, a run (stub model) writes proposed glosses
/// for every code and the rejected answers to the report, the next selection skips the glossed codes, and a confirmed or human gloss is never overwritten. Every row
/// the test writes belongs to its own run or test key and is removed at the end. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("FormGlossDb")]
public class FormGlossReviewDatabaseTests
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

    [Fact]
    public async Task List_FiltersByLemmaAndStatus_AndReview_ConfirmsEditsAndRejects()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var repository = new FormGlossRepository(factory);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        var userId = await connection.ExecuteScalarAsync<int>("""SELECT min("Id") FROM "unshackled-word"."Users" """);

        try
        {
            await connection.ExecuteAsync("""
                INSERT INTO "unshackled-word"."LemmaFormGlosses" ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId")
                VALUES (@Key, 'V-AAI-3S', '', 'er/sie/es löste', 'proposed', 'ai', @UserId)
                     , (@Key, 'V-PAI-1P', '', 'wir lösen', 'proposed', 'ai', @UserId)
                     , (@Key, 'V-PAI-3S', '', 'er/sie/es löst', 'confirmed', 'ai', @UserId)
                """, new { Key = TestKey, UserId = userId });

            var proposed = await repository.ListAsync("τεστ", FormGlossStatus.Proposed, 1, token);
            proposed.Rows.Select(r => r.Code).ShouldBe(["V-AAI-3S", "V-PAI-1P"]);
            (proposed.Total, proposed.Proposed, proposed.Confirmed, proposed.Rejected).ShouldBe((2, 2, 1, 0));
            (await repository.ListAsync("G9999", null, 1, token)).Total.ShouldBe(3);
            (await repository.ListAsync("g9999", FormGlossStatus.Confirmed, 1, token)).Rows.Single().Code.ShouldBe("V-PAI-3S");
            (await repository.ListAsync("G9999", FormGlossStatus.Proposed, 2, token)).Rows.ShouldBeEmpty();

            var confirmed = await repository.ReviewAsync(TestKey, "V-AAI-3S", "", FormGlossStatus.Confirmed, null, null, userId, token);
            (confirmed!.Gloss, confirmed.Status, confirmed.Source).ShouldBe(("er/sie/es löste", "confirmed", "ai"));

            var edited = await repository.ReviewAsync(TestKey, "V-PAI-1P", "", FormGlossStatus.Confirmed, "wir lösen auf", FormGlossSource.Human, userId, token);
            (edited!.Gloss, edited.Status, edited.Source).ShouldBe(("wir lösen auf", "confirmed", "human"));

            var rejected = await repository.ReviewAsync(TestKey, "V-PAI-3S", "", FormGlossStatus.Rejected, null, null, userId, token);
            (rejected!.Gloss, rejected.Status).ShouldBe(("er/sie/es löst", "rejected"));

            (await repository.ReviewAsync(TestKey, "V-XXX", "", FormGlossStatus.Confirmed, null, null, userId, token)).ShouldBeNull();
            (await repository.ListAsync("G9999", FormGlossStatus.Proposed, 1, token)).Rows.ShouldBeEmpty();
        }
        finally
        {
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."LemmaFormGlosses" WHERE "LemmaKey" = @Key""", new { Key = TestKey });
        }
    }

    [Fact]
    public async Task List_DecodesTheLabelOfARealGroup_AndARejectedAiGlossIsNotAskedAgain()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var repository = new FormGlossRepository(factory);
        var verbs = new FormGlossSelection("grc", "verb");
        var plan = (await repository.PlanAsync(verbs, 1, includeRejected: false, LuoKey, token)).SingleOrDefault();
        Assert.SkipWhen(plan is null || plan.Codes.All(c => c.Code != "V-AAI-3S"), "LemmaFormGroups has no λύω with an unglossed V-AAI-3S (run the forms rebuild).");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        var userId = await connection.ExecuteScalarAsync<int>("""SELECT min("Id") FROM "unshackled-word"."Users" """);

        try
        {
            await connection.ExecuteAsync("""
                INSERT INTO "unshackled-word"."LemmaFormGlosses" ("LemmaKey", "Code", "Suffix", "Gloss", "Status", "Source", "UserId")
                VALUES (@Key, 'V-AAI-3S', '', 'er/sie/es löste', 'proposed', 'ai', @UserId)
                """, new { Key = LuoKey, UserId = userId });

            var row = (await repository.ListAsync(LuoKey, FormGlossStatus.Proposed, 1, token)).Rows.Single(r => r.Code == "V-AAI-3S");
            row.Label.ShouldBe("Verb Aorist Aktiv Indikativ 3. Person Singular");
            row.Example.ShouldNotBeEmpty();
            row.Lemma.ShouldBe("λύω");

            await repository.ReviewAsync(LuoKey, "V-AAI-3S", "", FormGlossStatus.Rejected, null, null, userId, token);
            (await repository.PlanAsync(verbs, 1, includeRejected: false, LuoKey, token)).Single().Codes.ShouldNotContain(c => c.Code == "V-AAI-3S");
            (await repository.PlanAsync(verbs, 1, includeRejected: true, LuoKey, token)).Single().Codes.ShouldContain(c => c.Code == "V-AAI-3S");
        }
        finally
        {
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."LemmaFormGlosses" WHERE "LemmaKey" = @Key AND "Code" = 'V-AAI-3S'""", new { Key = LuoKey });
        }
    }
}
