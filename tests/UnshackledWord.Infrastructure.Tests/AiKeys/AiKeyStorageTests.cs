using System.Security.Cryptography;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.Persistence.Postgres.Services;

namespace UnshackledWord.Infrastructure.Tests.AiKeys;

/// <summary>
/// Roadmap 0032.2: an <see cref="AiSecret"/> in a log property renders as <c>***</c>, the list query never selects key material,
/// and <see cref="AiKeyRepository.ListForUserAsync"/> reads a stored row (real Postgres: set <c>UNSHACKLEDWORD_TEST_POSTGRES</c>,
/// otherwise skipped).
/// </summary>
public class AiKeyStorageTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private static string? ConnectionString => Environment.GetEnvironmentVariable(EnvVar);

    private sealed class CaptureSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    [Fact]
    public void DestructuringPolicy_RendersASecretAsMask()
    {
        var plain = "uwtest-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var sink = new CaptureSink();
        using (var logger = new LoggerConfiguration().ProtectAiSecrets().WriteTo.Sink(sink).CreateLogger())
        {
            var secret = AiSecret.From(plain);
            logger.Information("plain {Key}", secret);
            logger.Information("destructured {@Key}", secret);
            logger.Information("wrapped {@Holder}", new { Profile = "ollama", Key = secret });
        }

        sink.Events.Count.ShouldBe(3);
        foreach (var e in sink.Events)
        {
            var rendered = e.RenderMessage() + string.Join(' ', e.Properties.Values.Select(v => v.ToString()));
            rendered.ShouldNotContain(plain);
            rendered.ShouldNotContain(plain[^8..]);
            rendered.ShouldContain("***");
        }
    }

    [Fact]
    public void ListForUser_NeverSelectsKeyMaterial()
    {
        AiKeySql.ListForUser.ShouldNotContain("\"Nonce\"");
        AiKeySql.ListForUser.ShouldNotContain("\"Ciphertext\"");
        AiKeySql.ListForUser.ShouldNotContain("\"Tag\"");
    }

    [Fact]
    public async Task ListForUser_ReturnsTheStoredRowsMetadata()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:PostgresConnection"] = ConnectionString }).Build();
        var repository = new AiKeyRepository(new PostgresDbConnectionFactory(configuration, NullLogger<PostgresDbConnectionFactory>.Instance));
        await using var connection = new NpgsqlConnection(ConnectionString);
        var userId = await connection.QueryFirstAsync<int>("""SELECT "Id" FROM "unshackled-word"."Users" ORDER BY "Id" LIMIT 1""");
        const string profile = "uwtest-profile";
        var cipher = new AiKeyCipher(AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) }));
        var sealedKey = cipher.Encrypt(AiSecret.From("uwtest-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16))), new AiKeyContext(userId, profile, "ollama", "ollama.com"));
        await connection.ExecuteAsync("""
                                      INSERT INTO "unshackled-word"."UserAiKeys" ("UserId", "Profile", "Kind", "Host", "MasterKeyId", "Nonce", "Ciphertext", "Tag", "Last4")
                                      VALUES (@UserId, @Profile, 'ollama', 'ollama.com', @KeyId, @Nonce, @Ciphertext, @Tag, 'ab12')
                                      """, new { UserId = userId, Profile = profile, sealedKey.KeyId, sealedKey.Nonce, sealedKey.Ciphertext, sealedKey.Tag });
        try
        {
            var rows = await repository.ListForUserAsync(userId, token);

            var row = rows.Single(r => r.Profile == profile);
            row.Last4.ShouldBe("ab12");
            row.MasterKeyId.ShouldBe("k1");
            row.Host.ShouldBe("ollama.com");
            row.LastFailure.ShouldBeNull();
        }
        finally
        {
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."UserAiKeys" WHERE "UserId" = @UserId AND "Profile" = @Profile""", new { UserId = userId, Profile = profile });
        }
    }
}
