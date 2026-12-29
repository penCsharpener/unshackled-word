using System.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Infrastructure.GrammarForms;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Services;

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
    public async Task Search_GermanRendering_FindsGreekAndHebrew() => await WithRepositoryAsync(async (repository, groups) =>
    {
        var renderings = await repository.GetRenderingsAsync(null, TestContext.Current.CancellationToken);
        Assert.SkipWhen(renderings.Count == 0, "StatsStrongsRenderings is not populated (refresh the statistics).");

        var hits = LemmaSearch.Rank(LemmaSearch.Prepare(groups, renderings), LemmaSearchQuery.Parse("Zeichen"), 8).Select(h => h.BaseStrongs).ToList();

        hits.ShouldContain("G4592");
        hits.ShouldContain("H0226");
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

    private static async Task WithOccurrenceServiceAsync(Func<GrammarOccurrenceService, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var factory = new TestFactory(connectionString!);
        var forms = new LemmaFormsReadRepository(factory);
        Assert.SkipWhen((await forms.GetGroupsAsync(null, TestContext.Current.CancellationToken)).Count == 0, "LemmaFormGroups is empty (run the forms rebuild).");

        await test(new GrammarOccurrenceService(forms, new StrongsStatsRepository(new DbReader(factory, NullLogger<DbReader>.Instance)), new UnshackledWord.Infrastructure.Lxx.LxxStrongsOccurrenceRepository(factory)));
    }

    [Fact]
    public async Task Occurrences_OfLusasAorist_AreTheVersesWithThatFormAndMarkTheGermanWord() => await WithOccurrenceServiceAsync(async service =>
    {
        var outcome = await service.GetAsync("G3089 λύω", "V-AAP-NSM", "λύσας", null, null, 1, TestContext.Current.CancellationToken);

        var response = outcome.Response.ShouldNotBeNull();
        response.TotalItems.ShouldBe(2);
        response.Items.Count.ShouldBe(2);
        response.Items.ShouldAllBe(i => i.OriginalVerse.Any(t => t.Matched && FormKeyNormalizer.Key(t.Text, LemmaLanguage.Greek) == "λύσας"));
        response.Items.ShouldAllBe(i => i.Keyword.Any(t => t.Matched));
    });

    [Fact]
    public async Task Occurrences_ValidateParametersAndUnknownLemma() => await WithOccurrenceServiceAsync(async service =>
    {
        var token = TestContext.Current.CancellationToken;

        (await service.GetAsync("G9999 nope", "V-AAP-NSM", "λύσας", null, null, 1, token)).NotFound.ShouldBeTrue();
        (await service.GetAsync("G3089 λύω", "V-AAP-NSM", "λύσας", "ot", null, 1, token)).Error.ShouldBe("corpus");
        (await service.GetAsync("G3089 λύω", "V-AAP-NSM", "λύσας", null, "x", 1, token)).Error.ShouldBe("status");
        (await service.GetAsync("G3089 λύω", "V-AAP-NSM", "λύσας", null, null, 0, token)).Error.ShouldBe("page");
        (await service.GetAsync("G3089 λύω", "V-AAP-NSM", "λύσας", "nt", "proposed", 1, token)).Response!.TotalItems.ShouldBe(0);
        (await service.GetAsync("G3089 λύω", "V-AAP-NSM", "nonexistent", null, null, 1, token)).Response!.TotalItems.ShouldBe(0);
    });
}
