using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.AgentModels;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Tests.AgentModels;
using UnshackledWord.Infrastructure.Vocab;
using UnshackledWord.Persistence.Postgres.Services;
using UnshackledWord.TestTooling;

namespace UnshackledWord.Infrastructure.Tests.AiKeys;

/// <summary>
/// Roadmap 0032.10, adapter half: every provider kind answers with the generated sentinel key echoed back (401, 403, 400, 5xx, an unparsable
/// 200 answer, a network error, the model list). Every <see cref="AgentModelException"/> message, every model list error and the Serilog
/// events that log them (production <c>ProtectAiSecrets</c> policy) must contain neither the key nor its last 8 characters.
/// The run, endpoints, activities and contracts are covered in <c>Tooling.WebApi.Tests/AiKeyLeakTests</c>; the database half is
/// <see cref="AiKeyLeakDatabaseTests"/>.
/// </summary>
public class AiKeyLeakTests
{
    public static TheoryData<string, string> Kinds() => new()
    {
        { AgentProviderKinds.Anthropic, "https://api.anthropic.com" },
        { AgentProviderKinds.Gemini, "https://generativelanguage.googleapis.com" },
        { AgentProviderKinds.OpenAi, "https://api.openai.com/v1" },
        { AgentProviderKinds.Ollama, "https://ollama.com" },
    };

    private static string Echo(string sentinel) => JsonSerializer.Serialize(new
    {
        error = new { message = $"Invalid key {sentinel}; header 'Authorization: Bearer {sentinel}', x-goog-api-key: {sentinel}, encoded {Uri.EscapeDataString(sentinel + "+")}" },
    });

    /// <summary>A successful call whose answer text (not JSON) contains the key, in the shape of each provider.</summary>
    private static string BrokenAnswer(string kind, string sentinel)
    {
        var text = JsonSerializer.Serialize($"Sorry, I cannot use the key {sentinel} for this request.");
        return kind switch
        {
            AgentProviderKinds.Anthropic => $$$"""{"id":"m","stop_reason":"end_turn","content":[{"type":"text","text":{{{text}}}}],"usage":{"input_tokens":1,"output_tokens":1}}""",
            AgentProviderKinds.Gemini => $$$"""{"candidates":[{"content":{"parts":[{"text":{{{text}}}}]},"finishReason":"STOP"}],"usageMetadata":{"promptTokenCount":1,"candidatesTokenCount":1}}""",
            AgentProviderKinds.OpenAi => $$$"""{"id":"x","choices":[{"message":{"content":{{{text}}}},"finish_reason":"stop"}],"usage":{"prompt_tokens":1,"completion_tokens":1}}""",
            _ => $$$"""{"message":{"content":{{{text}}}},"done_reason":"stop","prompt_eval_count":1,"eval_count":1}""",
        };
    }

    private static IAgentModelClient Client(HttpMessageHandler http, string kind, string baseUrl, AiCredential credential) =>
        new AgentModelClientFactory(new HttpClient(http), AgentRetryPolicy.Immediate).Create(AgentModelTestData.Profile(kind, baseUrl), credential);

    /// <summary>Own key and operator key travel as the same <see cref="AiSecret"/>; both must be redacted.</summary>
    private static AiCredential Credential(string sentinel, bool operatorKey) =>
        operatorKey ? AiCredential.Operator(AiSecret.From(sentinel), 7) : AgentModelTestData.Credential(sentinel);

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task CompleteAsync_ShouldNotLeakTheKey_WhenTheProviderEchoesIt(string kind, string baseUrl)
    {
        foreach (var operatorKey in new[] { false, true })
        {
            var sentinel = AiKeyLeak.NewSentinel();
            using var log = new SerilogCapture();
            var echo = Echo(sentinel);
            var cases = new (string Name, Func<HttpMessageHandler> Http, AgentModelErrorKind Kind)[]
            {
                ("401", () => new FakeHttp().Add(HttpStatusCode.Unauthorized, echo), AgentModelErrorKind.Auth),
                ("403", () => new FakeHttp().Add(HttpStatusCode.Forbidden, echo), AgentModelErrorKind.Auth),
                ("400", () => new FakeHttp().Add(HttpStatusCode.BadRequest, echo), AgentModelErrorKind.BadRequest),
                ("429 until the retries end", () => Enumerable.Range(0, 5).Aggregate(new FakeHttp(), (h, _) => h.Add(HttpStatusCode.TooManyRequests, echo)), AgentModelErrorKind.Transient),
                ("200 with an answer that is not JSON", () => new FakeHttp().Ok(BrokenAnswer(kind, sentinel)), AgentModelErrorKind.SchemaFailure),
                ("network error", () => new ThrowingHttp(sentinel), AgentModelErrorKind.Transient),
            };

            var texts = new List<string?>();
            foreach (var (name, http, expected) in cases)
            {
                var error = await Should.ThrowAsync<AgentModelException>(() => Client(http(), kind, baseUrl, Credential(sentinel, operatorKey)).CompleteAsync(AgentModelTestData.Request(), CancellationToken.None));

                error.Kind.ShouldBe(expected, $"{kind} {name}");
                texts.Add(error.ToString());
                log.Logger.Warning(error, "Package failed ({Kind}): {Reason}", error.Kind, error.Message);
            }

            texts.AddRange(log.Texts);
            log.Events.ShouldBe(cases.Length);
            AiKeyLeak.ShouldNotContainKey(texts, sentinel);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task ListModelsAsync_ShouldNotLeakTheKey_WhenTheProviderEchoesIt(string kind, string baseUrl)
    {
        var sentinel = AiKeyLeak.NewSentinel();
        var profile = AgentModelTestData.Profile(kind, baseUrl);
        var texts = new List<string?>();

        foreach (var http in new HttpMessageHandler[] { new FakeHttp().Add(HttpStatusCode.Unauthorized, Echo(sentinel)), new FakeHttp().Add(HttpStatusCode.BadGateway, Echo(sentinel)), new FakeHttp().Ok($"not json {sentinel}"), new ThrowingHttp(sentinel) })
        {
            var listing = await new AgentModelClientFactory(new HttpClient(http), AgentRetryPolicy.Immediate).ListModelsAsync(profile, Credential(sentinel, false), CancellationToken.None);

            listing.Status.ShouldNotBe(AgentModelListStatus.Ok);
            texts.Add(listing.Error);
            texts.Add(string.Join(",", listing.Tags));
        }

        AiKeyLeak.ShouldNotContainKey(texts, sentinel);
    }

    [Fact]
    public void Serilog_ShouldRenderTheSecretAsMask_WhenTheSecretOrTheCredentialIsLogged()
    {
        var sentinel = AiKeyLeak.NewSentinel();
        using var log = new SerilogCapture();
        var secret = AiSecret.From(sentinel);

        log.Logger.Information("secret {Secret} {@Destructured} credential {@Credential}", secret, secret, AiCredential.Own(secret, 7, 3, DateTime.UtcNow));

        log.Events.ShouldBe(1);
        log.Texts.ShouldContain(t => t.Contains(SecretRedactor.Mask));
        AiKeyLeak.ShouldNotContainKey(log.Texts, sentinel);
    }

    /// <summary>Fails every request like a refused connection whose message names the auth header.</summary>
    private sealed class ThrowingHttp(string sentinel) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException($"Connection refused while sending 'Authorization: Bearer {sentinel}' ({sentinel})");
    }
}

/// <summary>A Serilog logger with the production destructuring policy and an in-memory sink: rendered message, properties, exception.</summary>
public sealed class SerilogCapture : IDisposable
{
    private readonly ConcurrentQueue<string> _texts = new();
    private readonly Logger _logger;
    private int _events;

    public SerilogCapture()
    {
        _logger = new LoggerConfiguration().MinimumLevel.Verbose().ProtectAiSecrets().WriteTo.Sink(new Sink(this)).CreateLogger();
    }

    public Serilog.ILogger Logger => _logger;

    public int Events => _events;

    public IReadOnlyCollection<string> Texts => _texts;

    public void Dispose() => _logger.Dispose();

    private sealed class Sink(SerilogCapture capture) : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            Interlocked.Increment(ref capture._events);
            capture._texts.Enqueue(logEvent.RenderMessage());
            foreach (var property in logEvent.Properties)
            {
                capture._texts.Enqueue($"{property.Key}={property.Value}");
            }

            if (logEvent.Exception is { } exception)
            {
                capture._texts.Enqueue(exception.ToString());
            }
        }
    }
}

/// <summary>
/// Roadmap 0032.10, database half: the sentinel stored as own key (<c>UserAiKeys</c>, admin log), a vocab root run against a fake provider that
/// answers 401 with the key echoed, then <c>AgentRuns.StatusNote</c>, <c>VocabRootRunItems</c>, <c>AdminLog.Details</c> and the key row
/// are read back as text and must contain neither the key nor its last 8 characters. Set <c>UNSHACKLEDWORD_TEST_POSTGRES</c>, otherwise skipped.
/// </summary>
[Collection("VocabDatabase")]
public class AiKeyLeakDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Profile = "leaktest";

    private static string? ConnectionString => Environment.GetEnvironmentVariable(EnvVar);

    [Fact]
    public async Task VocabRootRun_ShouldNotStoreTheKey_WhenTheProviderEchoesItIn401()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ConnectionString), $"{EnvVar} is not set.");
        var token = TestContext.Current.CancellationToken;
        var sentinel = AiKeyLeak.NewSentinel();

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:PostgresConnection"] = ConnectionString,
            [$"AgentMapping:Profiles:{Profile}:Kind"] = AgentProviderKinds.Ollama,
            [$"AgentMapping:Profiles:{Profile}:BaseUrl"] = "https://ollama.leak.test",
            [$"AgentMapping:Profiles:{Profile}:Model"] = "m",
        }).Build();
        var options = AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) });
        var cipher = new AiKeyCipher(options);
        var factory = new PostgresDbConnectionFactory(configuration, NullLogger<PostgresDbConnectionFactory>.Instance);
        var keys = new AiKeyRepository(factory, new AdminLogRepository(factory));
        var service = new AiKeyService(keys, options, AgentProfiles.From(configuration), cipher);
        var resolver = new AiKeyResolver(keys, options, cipher);
        var forms = new VocabFormRepository(factory);
        var roots = new VocabRootRunRepository(factory);
        var runs = new AgentRunRepository(factory);
        var prompts = new AgentPromptProvider(AgentPromptProvider.ResolveDirectory(configuration));
        var runService = new VocabRootRunService(forms, roots, runs, new AgentStoreRepository(factory), prompts, resolver, UnshackledWord.Application.Features.RuntimeSettings.ProfileOnlyAgentRunCaps.Instance, configuration);
        var http = new FakeHttp();
        for (var i = 0; i < 5; i++)
        {
            http.Add(HttpStatusCode.Unauthorized, JsonSerializer.Serialize(new { error = $"unauthorized: key {sentinel} (Bearer {sentinel})" }));
        }

        var executor = new VocabRootRunExecutor(forms, roots, factory, runs, new AgentModelClientFactory(http.Client(), AgentRetryPolicy.Immediate), prompts, resolver, configuration, NullLogger<VocabRootRunExecutor>.Instance);

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(token);
        var userId = await connection.QueryFirstAsync<int>("""SELECT "Id" FROM "unshackled-word"."Users" ORDER BY "Id" LIMIT 1""");
        var adminLogBefore = await connection.QuerySingleAsync<long>("""SELECT COALESCE(max("Id"), 0)::int8 FROM "unshackled-word"."AdminLog" """);
        int? runId = null;

        try
        {
            (await service.SetAsync(userId, Profile, AiSecret.From(sentinel), token)).Status.ShouldBe(AiKeySetStatus.Ok);
            // the first entry that still needs a root (or has a prefill row); one entry, one model call
            var created = await runService.CreateRunAsync(new StartVocabRootRunRequest { Course = "nt-greek", Limit = 1, Profile = Profile, CheckPrefill = true }, userId, token);
            Assert.SkipWhen(created.Outcome == AgentRunPrepareOutcome.NotFound, "every nt-greek entry already has an agent or manual root.");
            created.Outcome.ShouldBe(AgentRunPrepareOutcome.Ok, created.Error);
            runId = created.RunId;

            await executor.RunAsync(created.RunId, token);

            http.Requests.ShouldNotBeEmpty("the fake provider must have been called with the key");
            var run = (await runs.GetRunAsync(created.RunId, token))!;
            run.Status.ShouldBe(AgentRunStatuses.Failed);
            run.StatusNote.ShouldNotBeNull();
            run.StatusNote.ShouldContain("abgelehnt");
            (await service.RemoveAsync(userId, Profile, token)).ShouldBeTrue();

            var texts = new List<string?> { run.StatusNote };
            texts.AddRange(await connection.QueryAsync<string>("""SELECT row_to_json(r)::text FROM "unshackled-word"."AgentRuns" r WHERE r."Id" = @Id""", new { Id = created.RunId }));
            texts.AddRange(await connection.QueryAsync<string>("""SELECT row_to_json(i)::text FROM "unshackled-word"."VocabRootRunItems" i WHERE i."AgentRunId" = @Id""", new { Id = created.RunId }));
            var adminLog = (await connection.QueryAsync<string>("""SELECT row_to_json(a)::text FROM "unshackled-word"."AdminLog" a WHERE a."Id" > @Before""", new { Before = adminLogBefore })).ToList();
            adminLog.Count.ShouldBeGreaterThanOrEqualTo(2, "ai_key_set and ai_key_removed");
            texts.AddRange(adminLog);

            AiKeyLeak.ShouldNotContainKey(texts, sentinel);
        }
        finally
        {
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."UserAiKeys" WHERE "UserId" = @UserId AND "Profile" = @Profile""", new { UserId = userId, Profile });
            if (runId is { } id)
            {
                await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."VocabRootRunItems" WHERE "AgentRunId" = @Id""", new { Id = id });
                await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."AgentRuns" WHERE "Id" = @Id""", new { Id = id });
            }
        }
    }
}
