using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Infrastructure.PlaceLocations;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0048.1 against a real Postgres. The repository commits its own transaction, so the test only runs while no place locations are imported (it
/// never destroys an import) and empties the tables again. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
public class GeoPlaceDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    [Fact]
    public async Task An_import_replaces_the_rows_of_the_one_before()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(token);
            return (System.Data.IDbConnection)connection;
        });
        var repository = new GeoPlaceRepository(factory);
        Assert.SkipWhen(await repository.GetLastImportAsync(token) is not null, "The place locations of this database are imported.");

        await using var setup = new NpgsqlConnection(connectionString);
        try
        {
            var counts = new GeoImportCounts(2, 1, 1, 0, 0, 0, 0, 0, 0);
            GeoPlace[] places =
            [
                new("a000001", "Secure", "secure", "river", GeoCertainties.Secure, "Now", 36.3, 33.5, GeoPointKinds.Center, 5000),
                new("a000002", "Disputed", "disputed", null, GeoCertainties.Disputed, null, null, null, null, null),
            ];
            await repository.ReplaceAsync(new("a", "h", 1), counts, places, [new("a000002", 1, "Here", 400)], [new("H0071", 12005012, 12005012, "a000001")], token);
            await repository.ReplaceAsync(new("b", "h", 1), counts, places[..1], [], [new("H0071", 12005012, 12005012, "a000001")], token);

            (await repository.GetLastImportAsync(token)).ShouldBe(new GeoImportKey("b", "h", 1));
            (await setup.ExecuteScalarAsync<long>("""SELECT count(*) FROM "unshackled-word"."GeoPlaces" """)).ShouldBe(1);
            (await setup.ExecuteScalarAsync<long>("""SELECT count(*) FROM "unshackled-word"."GeoPlaceCandidates" """)).ShouldBe(0);
            (await setup.ExecuteScalarAsync<double>("""SELECT "Longitude" FROM "unshackled-word"."GeoPlaces" """)).ShouldBe(36.3);
        }
        finally
        {
            await setup.ExecuteAsync("""
                TRUNCATE "unshackled-word"."GeoPlaceVerses", "unshackled-word"."GeoPlaceCandidates", "unshackled-word"."GeoPlaces", "unshackled-word"."GeoImports"
                """);
        }
    }
}
