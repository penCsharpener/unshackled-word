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
        var repository = new GeoPlaceRepository(Factory(connectionString, token));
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
            var disputed = await repository.GetPlacesOfVerseAsync("H0071", 12005012, token);
            disputed.ShouldBe([places[0]]);
            (await repository.GetCandidatesAsync("a000002", token)).ShouldBe([new GeoPlaceCandidate("a000002", 1, "Here", 400)]);
            (await repository.GetPlacesOfVerseAsync("H0071", 12005013, token)).ShouldBeEmpty();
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

    // Reads only, so it also runs against an imported database.
    [Fact]
    public async Task The_reads_of_an_imported_verse_map_to_the_records()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        var repository = new GeoPlaceRepository(Factory(connectionString, token));
        await using var setup = new NpgsqlConnection(connectionString);
        var row = await setup.QueryFirstOrDefaultAsync<(string StepStrongs, int HebRefId, string GeoPlaceId)?>("""
            SELECT v."StepStrongs", v."HebRefId", v."GeoPlaceId"
            FROM "unshackled-word"."GeoPlaceVerses" v
            JOIN "unshackled-word"."GeoPlaceCandidates" c ON c."GeoPlaceId" = v."GeoPlaceId"
            LIMIT 1
            """);
        Assert.SkipWhen(row is null, "No place locations are imported.");

        (await repository.GetPlacesOfVerseAsync(row.Value.StepStrongs, row.Value.HebRefId, token)).Select(p => p.Id).ShouldContain(row.Value.GeoPlaceId);
        (await repository.GetCandidatesAsync(row.Value.GeoPlaceId, token)).ShouldNotBeEmpty();
    }

    // Roadmap 0048.5. Genesis 32 starts one verse earlier in Hebrew: Mahanaim stands in 32:2 in English and in 32:3 for the reader.
    [Theory]
    [InlineData(6, 15, "Jerusalem", new[] { 8, 63 })]
    [InlineData(1, 32, "Mahanaim", new[] { 3 })]
    public async Task A_chapter_comes_with_its_verses_in_reader_counting(int book, int chapter, string name, int[] verses)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        var repository = new GeoPlaceRepository(Factory(connectionString, token));
        Assert.SkipWhen(await repository.GetLastImportAsync(token) is null, "No place locations are imported.");

        var response = await new PlacesChapterService(repository).GetChapterAsync(book, chapter, token);

        response!.Places.ShouldAllBe(p => p.Verses.Count > 0);
        response.Places.Single(p => p.Name == name).Verses.ShouldBe(verses);
    }

    private static IDbConnectionFactory Factory(string connectionString, CancellationToken token)
    {
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(token);
            return (System.Data.IDbConnection)connection;
        });
        return factory;
    }
}
