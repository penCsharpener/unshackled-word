using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Infrastructure.Speakers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0041.3 against a real Postgres. The repository commits its own transaction, so the test only runs while the speaker cache is empty (it never
/// destroys an imported one) and empties it again. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("speaker-database")]
public class SpeakerSourceDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    [Fact]
    public async Task The_cache_is_replaced_and_an_unchanged_one_is_not_written()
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
        var repository = new SpeakerSourceRepository(factory);
        Assert.SkipWhen(await repository.HasImportAsync(token), "The speaker cache of this database is filled.");

        await using var setup = new NpgsqlConnection(connectionString);
        var speakerId = await setup.ExecuteScalarAsync<int>("""
            INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn") VALUES ('test-source', 'test', 'test') RETURNING "Id"
            """);
        try
        {
            SpeakerSourceRow[] rows =
            [
                new(43001001, 1, 0, speakerId, [], SpeakerOrigins.Span),
                new(43001001, 1, 1, speakerId, [speakerId], SpeakerOrigins.Verse),
                new(43001001, 2, 0, null, [], SpeakerOrigins.Open),
            ];
            SpeakerImportMarker[] imports = [new("speaker-quotations", "a"), new("glyssen", "b")];

            (await repository.ReplaceAsync(rows, imports, token)).ShouldBeTrue();
            (await repository.ReplaceAsync(rows, imports, token)).ShouldBeFalse();
            (await repository.HasImportAsync(token)).ShouldBeTrue();
            (await repository.ReplaceAsync(rows, [new("speaker-quotations", "c"), new("glyssen", "b")], token)).ShouldBeTrue();
            (await repository.ReplaceAsync(rows[..1], imports, token)).ShouldBeTrue();
            (await setup.ExecuteScalarAsync<long>("""SELECT count(*) FROM "unshackled-word"."SpeakerSourceWords" """)).ShouldBe(1);
        }
        finally
        {
            await setup.ExecuteAsync("""TRUNCATE "unshackled-word"."SpeakerSourceWords", "unshackled-word"."SpeakerImports" """);
            await setup.ExecuteAsync("""DELETE FROM "unshackled-word"."Speakers" WHERE "Key" = 'test-source' """);
        }
    }
}
