using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Grammar;
using UnshackledWord.Infrastructure.GrammarForms;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0037.6: the per-lemma refresh of the Greek groups against a database whose forms were rebuilt. The write runs in a transaction that is rolled back.
/// Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
public class GrammarFormsRefreshDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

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
    public async Task RefreshOfOneBaseNumber_RewritesOnlyThatLemma_AndLeavesNtAndLxxRowsEqual()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var repository = new GrammarFormsRepository(factory);
        var candidates = GrammarFormsRebuildService.StrongsCandidates(["G3089"]);

        using var connection = await factory.CreateDbConnectionAsync(token);
        const string countSql = """
                                SELECT f."Corpus" || '/' || f."Status" AS "Kind", count(*)::int4 AS "Rows"
                                FROM "unshackled-word"."LemmaForms" f
                                    JOIN "unshackled-word"."LemmaFormGroups" g ON g."Id" = f."GroupId"
                                WHERE 1=1
                                    AND g."BaseStrongs" = @Base
                                GROUP BY f."Corpus", f."Status"
                                ORDER BY 1
                                """;
        var before = (await connection.QueryAsync<(string Kind, int Rows)>(new CommandDefinition(countSql, new { Base = "G3089" }, cancellationToken: token))).ToList();
        Assert.SkipWhen(before.Count == 0, "LemmaForms has no G3089 rows (run the forms rebuild).");

        var otherBefore = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*)::int4 FROM \"unshackled-word\".\"LemmaForms\"", cancellationToken: token));

        var sources = (await repository.GetGreekNtFormsAsync(candidates, token)).Concat(await repository.GetGreekLxxFormsAsync(candidates, token));
        var lexicon = (await repository.GetGreekLexiconAsync(candidates, token)).ToDictionary(e => e.Strongs, StringComparer.Ordinal);
        var build = GreekFormsBuilder.Build(sources, GreekMorphologyDecoder.Decode, lexicon);

        using var transaction = connection.BeginTransaction();

        // Other database tests write λύω's rows in parallel: wait for them first, so the watch times the refresh only
        await GrammarFormsRepository.LockFormWritesAsync(connection, transaction, token);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await GrammarFormsRepository.ReplaceGreekGroupsAsync(connection, transaction, ["G3089"], build, token);
        watch.Stop();

        var after = (await connection.QueryAsync<(string Kind, int Rows)>(new CommandDefinition(countSql, new { Base = "G3089" }, transaction, cancellationToken: token))).ToList();
        var otherAfter = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*)::int4 FROM \"unshackled-word\".\"LemmaForms\"", transaction: transaction, cancellationToken: token));
        transaction.Rollback();

        after.ShouldBe(before);
        otherAfter.ShouldBe(otherBefore);
        after.Select(a => a.Kind).ShouldContain("lxx/proposed");
        watch.ElapsedMilliseconds.ShouldBeLessThan(2_000);
    }

    [Fact]
    public async Task Rebuild_FillsGlossDe_FromTheFirstAcceptedVocabMeaning()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var token = TestContext.Current.CancellationToken;
        using var factory = new TestFactory(connectionString!);
        var repository = new GrammarFormsRepository(factory);
        var candidates = GrammarFormsRebuildService.StrongsCandidates(["G3089"]);

        using var connection = await factory.CreateDbConnectionAsync(token);
        const string glossSql = """
                                SELECT g."GlossDe"
                                FROM "unshackled-word"."LemmaFormGroups" g
                                WHERE 1=1
                                    AND g."BaseStrongs" = 'G3089'
                                """;
        const string clearSql = """
                                UPDATE "unshackled-word"."LemmaFormGroups" g
                                SET "GlossDe" = NULL
                                WHERE 1=1
                                    AND g."BaseStrongs" = 'G3089'
                                """;
        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*)::int4 FROM \"unshackled-word\".\"LemmaFormGroups\" WHERE \"BaseStrongs\" = 'G3089'", cancellationToken: token));
        Assert.SkipWhen(exists == 0, "LemmaFormGroups has no G3089 group (run the forms rebuild).");

        var sources = (await repository.GetGreekNtFormsAsync(candidates, token)).Concat(await repository.GetGreekLxxFormsAsync(candidates, token));
        var lexicon = (await repository.GetGreekLexiconAsync(candidates, token)).ToDictionary(e => e.Strongs, StringComparer.Ordinal);
        var build = GreekFormsBuilder.Build(sources, GreekMorphologyDecoder.Decode, lexicon);

        using var transaction = connection.BeginTransaction();
        await GrammarFormsRepository.LockFormWritesAsync(connection, transaction, token);

        // Per-lemma refresh inserts fresh groups and fills GlossDe for them
        await GrammarFormsRepository.ReplaceGreekGroupsAsync(connection, transaction, ["G3089"], build, token);
        var afterRefresh = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(glossSql, transaction: transaction, cancellationToken: token));

        // The full rebuild's refresh (all groups) catches up a stale gloss
        await connection.ExecuteAsync(new CommandDefinition(clearSql, transaction: transaction, cancellationToken: token));
        await GrammarFormsRepository.RefreshGlossDeAsync(connection, transaction, null, token);
        var afterFull = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(glossSql, transaction: transaction, cancellationToken: token));
        transaction.Rollback();

        afterRefresh.ShouldBe("lösen");
        afterFull.ShouldBe("lösen");
    }
}
