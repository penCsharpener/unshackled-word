using System.Data;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Infrastructure.GrammarForms;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0037.2: the public Grammatik reads against a database whose forms were rebuilt (Greek NT, 0037.1). Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
public class LemmaFormsReadDatabaseTests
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

    private static async Task WithRepositoryAsync(Func<LemmaFormsReadRepository, IReadOnlyList<LemmaGroupInfo>, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var factory = new TestFactory(connectionString!);
        var repository = new LemmaFormsReadRepository(factory);
        var groups = await repository.GetGroupsAsync(null, TestContext.Current.CancellationToken);
        Assert.SkipWhen(groups.Count == 0, "LemmaFormGroups is empty (run the forms rebuild).");

        await test(repository, groups);
    }

    [Theory]
    [InlineData("luo")]
    [InlineData("λυω")]
    [InlineData("G3089")]
    [InlineData("λύω G3089")]
    public async Task Search_ListsLuoFirst(string q) => await WithRepositoryAsync((_, groups) =>
    {
        var hits = LemmaSearch.Rank(groups, LemmaSearchQuery.Parse(q), 20);

        hits[0].LemmaKey.ShouldBe("G3089 λύω");
        return Task.CompletedTask;
    });

    [Fact]
    public async Task Search_StrongsPrefix_ListsOnlyTheHundred() => await WithRepositoryAsync((_, groups) =>
    {
        var hits = LemmaSearch.Rank(groups, LemmaSearchQuery.Parse("G30"), 50);

        hits.ShouldNotBeEmpty();
        hits.ShouldAllBe(h => string.CompareOrdinal(h.BaseStrongs, "G3000") >= 0 && string.CompareOrdinal(h.BaseStrongs, "G3099") <= 0);
        return Task.CompletedTask;
    });

    [Fact]
    public async Task FindGroup_ReturnsRowsAndNullForUnknownKey() => await WithRepositoryAsync(async (repository, _) =>
    {
        var group = await repository.FindGroupAsync("G3089 λύω", TestContext.Current.CancellationToken);

        group.ShouldNotBeNull();
        group.GlossDe.ShouldBe("lösen");
        (await repository.GetFormsAsync(group.Id, TestContext.Current.CancellationToken)).ShouldNotBeEmpty();
        (await repository.FindGroupAsync("G9999 nope", TestContext.Current.CancellationToken)).ShouldBeNull();
    });
}
