using System.Data;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Seeding.Derived;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

/// <summary>
/// The runner against a migrated database with the STEP lexicon. It rewrites the derived table <c>StrongsGreekHebrewLinks</c>. Needs
/// <c>UNSHACKLEDWORD_TEST_POSTGRES</c> and is skipped otherwise.
/// </summary>
public class StrongsLinkRunnerDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private const string CountAll = """
        SELECT count(*)
        FROM "unshackled-word"."StrongsGreekHebrewLinks"
        """;

    private const string CountPair = """
        SELECT count(*)
        FROM "unshackled-word"."StrongsGreekHebrewLinks" k
        JOIN "unshackled-word"."StepStrongsLexicon" g ON g."Id" = k."GreekLexiconId"
        JOIN "unshackled-word"."StepStrongsLexicon" h ON h."Id" = k."HebrewLexiconId"
        WHERE 1=1
            AND g."LanguageId" = 2
            AND g."Number" = @Greek
            AND h."LanguageId" = 0
            AND h."Number" = @Hebrew
        """;

    [Fact]
    public async Task Sodom_and_Gomorrah_are_linked_between_Greek_and_Hebrew_and_a_second_run_gives_the_same_table()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrEmpty(connectionString), $"{EnvVar} is not set.");

        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            return (IDbConnection)connection;
        });
        var runner = new StrongsLinkRunner(factory, NullLogger<StrongsLinkRunner>.Instance);

        await runner.Run(TestContext.Current.CancellationToken);
        using var connection = new NpgsqlConnection(connectionString);
        var first = await connection.ExecuteScalarAsync<int>(CountAll);
        (await connection.ExecuteScalarAsync<int>(CountPair, new { Greek = 4670, Hebrew = 5467 })).ShouldBe(1);
        (await connection.ExecuteScalarAsync<int>(CountPair, new { Greek = 1116, Hebrew = 6017 })).ShouldBe(1);

        await runner.Run(TestContext.Current.CancellationToken);
        (await connection.ExecuteScalarAsync<int>(CountAll)).ShouldBe(first);
    }
}
