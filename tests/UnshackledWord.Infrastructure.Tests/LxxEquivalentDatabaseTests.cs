using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Infrastructure.Lxx;
using UnshackledWord.Infrastructure.Macula;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0043.3 against a database with the MACULA import and the LXX text. Computes the derived columns only, which any run of the step <c>macula</c>
/// does as well. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c> and while the Greek columns are empty.
/// </summary>
public class LxxEquivalentDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private const string TokenRow = """
                                    SELECT m."LxxForm"
                                         , m."LxxStrongs"
                                         , w."Greek"
                                    FROM "unshackled-word"."MaculaHebrewTokens" m
                                             LEFT JOIN "unshackled-word"."LxxWords" w ON w."Id" = m."LxxWordId"
                                    WHERE m."Id" = @Id
                                    """;

    [Fact]
    public async Task Second_run_writes_nothing_and_genesis_1_1_has_its_greek_words()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        var service = new LxxEquivalentService(new LxxEquivalentRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString)),
            NullLogger<LxxEquivalentService>.Instance);

        await service.MatchAllAsync(TestContext.Current.CancellationToken);
        (await service.MatchAllAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        await using var connection = new NpgsqlConnection(connectionString);
        var reshit = await connection.QuerySingleAsync<(string Form, string Strongs, string Greek)>(TokenRow, new { Id = "o010010010012" });
        // Swete prints the opening of the book in unaccented capitals (ΕΝ ΑΡΧΗ).
        reshit.ShouldBe(("ΑΡΧΗ", "G0746", "ΑΡΧΗ"));
    }

    [Fact]
    public async Task Refresh_with_a_wrong_token_count_throws_and_changes_nothing()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        var repository = new MaculaTokenRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString));
        var token = new MaculaToken("o010010010012", 1, 1, 1, 1, 2, "x", "noun", [], [], Greek: "falsch");

        await Should.ThrowAsync<InvalidOperationException>(() => repository.RefreshLxxSourceAsync([token], TestContext.Current.CancellationToken));

        await using var connection = new NpgsqlConnection(connectionString);
        (await connection.QuerySingleAsync<string>("""
                                                   SELECT m."LxxSourceForm"
                                                   FROM "unshackled-word"."MaculaHebrewTokens" m
                                                   WHERE m."Id" = 'o010010010012'
                                                   """)).ShouldNotBe("falsch");
    }

    private static async Task<string> ConnectionStringOrSkipAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var hasInput = await new LxxEquivalentRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString!)).HasInputAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(!hasInput, "MACULA's Greek columns or the LXX text are not imported in this database.");
        return connectionString!;
    }
}
