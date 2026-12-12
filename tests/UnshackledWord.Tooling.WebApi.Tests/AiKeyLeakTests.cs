using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.WebApi.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.AgentModels;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.TestTooling;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using ListKeysEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.List.Endpoint;
using ProfilesEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.AgentRuns.Profiles.Endpoint;
using RemoveKeyEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.Remove.Endpoint;
using RewrapEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Admin.AiKeys.Rewrap.Endpoint;
using SetKeyEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.Set.Endpoint;
using StatusEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Admin.AiKeys.Status.Endpoint;
using TestKeyEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Auth.AiKeys.Test.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>
/// Roadmap 0032.10: a generated sentinel key (never a real key) travels through a whole run whose fake provider answers 401 and echoes the key
/// back, through every key endpoint of 0032.2–0032.9 and the run endpoints, as own key and as operator key. Serilog events (test sink, with the
/// production <c>ProtectAiSecrets</c> policy), <see cref="Activity"/> tags, the run's <c>StatusNote</c>, every response and every value handed to
/// a repository (admin log details included) must contain neither the key nor its last 8 characters. All in memory, no database
/// (the database half is <c>Infrastructure.Tests/AiKeys/AiKeyLeakDatabaseTests</c>). These tests must stay in the suite (09-risks.md).
/// </summary>
public class AiKeyLeakTests
{
    private const int UserId = 2;
    private const int RunId = 1;
    private const string Profile = "leak";

    // ---- the run and every endpoint -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(AiKeySources.Own)]
    [InlineData(AiKeySources.Operator)]
    public async Task RunAndEndpoints_ShouldNotLeakTheKey_WhenTheProviderEchoesItIn401(string source)
    {
        var sentinel = AiKeyLeak.NewSentinel();
        using var capture = new LeakCapture();
        var http = new EchoingProvider(sentinel);
        await using var world = new LeakWorld(sentinel, source, capture, http);
        var texts = new List<string?>();

        // 1. the run: 401 with the key echoed in the body, the run fails with the key's reason
        await world.Get<AgentRunExecutor>().RunAsync(RunId, TestContext.Current.CancellationToken);

        world.Run.Status.ShouldBe(AgentRunStatuses.Failed);
        world.Run.StatusNote.ShouldNotBeNull();
        world.Run.StatusNote.ShouldContain("abgelehnt");
        http.Calls.ShouldBeGreaterThan(0, "the provider must have been called with the key");
        http.SawKey.ShouldBeTrue("the sentinel must be the key the adapter sent, otherwise the test proves nothing");
        texts.Add(world.Run.StatusNote);
        texts.Add(LeakText.Json(AgentRunMapper.ToDto(world.Run, false))); // List, GetStatus, Start and Resume answer this DTO

        // 2. key endpoints (0032.2, 0032.3, 0032.7), the key test answers 401 with the echo too
        texts.AddRange(await world.CallAsync(world.Endpoint<TestKeyEndpoint>(), new TestAiKeyRequest { Profile = Profile }));
        texts.AddRange(await world.CallAsync(world.Endpoint<ListKeysEndpoint>()));

        // 3. master key rotation (0032.9)
        texts.AddRange(await world.CallAsync(world.Endpoint<StatusEndpoint>(UserId)));
        texts.AddRange(await world.CallAsync(world.Endpoint<RewrapEndpoint>(UserId)));
        if (source == AiKeySources.Own)
        {
            world.Keys.Rows.Single().Sealed.KeyId.ShouldBe(LeakWorld.ActiveKeyId, "the rewrap must have re-encrypted the row");
        }

        // 4. run profiles, estimate and resume (0032.5, 0032.7)
        texts.AddRange(await world.CallAsync(world.Endpoint<ProfilesEndpoint>()));
        var service = world.Get<IAgentRunService>();
        var estimate = await service.EstimateAsync(new EstimateAgentRunRequest { Book = 41, FromChapter = 1, FromVerse = 1, ToVerse = 2, Profile = Profile }, UserId, TestContext.Current.CancellationToken);
        texts.Add(LeakText.Json(estimate));
        var resume = await service.PrepareResumeAsync(new ResumeAgentRunRequest { RunId = RunId }, UserId, false, TestContext.Current.CancellationToken);
        texts.Add(LeakText.Json(resume));

        // 5. save the key again (0032.3: save runs the key test, 401 again), then remove it (0032.3/0032.4)
        texts.AddRange(await world.CallAsync(world.Endpoint<SetKeyEndpoint>(), new SetAiKeyRequest { Profile = Profile, ApiKey = sentinel }));
        texts.AddRange(await world.CallAsync(world.Endpoint<TestKeyEndpoint>(), new TestAiKeyRequest { Profile = Profile }));
        texts.AddRange(await world.CallAsync(world.Endpoint<RemoveKeyEndpoint>(), new DeleteAiKeyRequest { Profile = Profile }));
        world.Keys.Log.ShouldContain(l => l.StartsWith("MarkFailedAsync"), "the 401 of the key test must have marked the row rejected");
        world.Keys.Rows.ShouldBeEmpty();

        // everything written somewhere: repository calls (admin log details, failure marks, run notes), logs, activities
        texts.AddRange(world.Persisted());
        texts.AddRange(capture.Texts);

        capture.Events.ShouldBeGreaterThan(0, "the Serilog test sink must have seen the run's log events");
        capture.ActivityNames.ShouldContain("agent.run");
        AiKeyLeak.ShouldNotContainKey(texts, sentinel);
    }

    [Fact]
    public void ShouldNotContainKey_ShouldFail_WhenOnlyTheLast8CharactersAppear()
    {
        var sentinel = AiKeyLeak.NewSentinel();

        Should.Throw<ShouldAssertException>(() => AiKeyLeak.ShouldNotContainKey(["key …" + sentinel[^8..]], sentinel));
        Should.Throw<ShouldAssertException>(() => AiKeyLeak.ShouldNotContainKey([sentinel], sentinel));
        AiKeyLeak.ShouldNotContainKey(["key …" + sentinel[^4..]], sentinel); // Last4 is shown to the owner on purpose
    }

    [Fact]
    public void Serilog_ShouldRenderAnAiSecretAsMask_WhenItIsALogProperty()
    {
        var sentinel = AiKeyLeak.NewSentinel();
        using var capture = new LeakCapture();
        var logger = capture.LoggerFactory.CreateLogger("leak");
        var secret = AiSecret.From(sentinel);

        logger.LogWarning("key {Key} credential {@Credential}", secret, AiCredential.Own(secret, UserId, 3, DateTime.UtcNow));
        capture.Logger.Information("serilog {@Secret} {Plain}", secret, secret);

        capture.Events.ShouldBe(2);
        AiKeyLeak.ShouldNotContainKey(capture.Texts, sentinel);
    }

    // ---- contracts ----------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The only request property that may carry a key is <see cref="SetAiKeyRequest.ApiKey"/>; nothing else of <c>Domain.WebApi</c> is named
    /// like a key, secret or ciphertext. <c>CreateApiTokenResponse.Secret</c> is the MCP propose token of roadmap 0016 (shown once by design,
    /// only its hash is stored); it is not an AI key and stays allowed.
    /// </summary>
    [Fact]
    public void Contracts_ShouldNotExposeKeyProperties_ExceptSetAiKeyRequestApiKey()
    {
        var allowed = new HashSet<string> { $"{nameof(SetAiKeyRequest)}.{nameof(SetAiKeyRequest.ApiKey)}", $"{nameof(CreateApiTokenResponse)}.{nameof(CreateApiTokenResponse.Secret)}" };
        var names = new Regex("ApiKey|Secret|Ciphertext", RegexOptions.IgnoreCase);

        var offending = typeof(SetAiKeyRequest).Assembly.GetTypes()
            .Where(t => t.IsPublic || t.IsNestedPublic)
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static).Select(p => $"{t.Name}.{p.Name}"))
            .Where(n => names.IsMatch(n[(n.LastIndexOf('.') + 1)..]) && !allowed.Contains(n))
            .ToList();

        offending.ShouldBeEmpty();
        typeof(SetAiKeyRequest).GetProperty(nameof(SetAiKeyRequest.ApiKey)).ShouldNotBeNull("the allow-list must name a real property");
    }

    // ---- configuration files ------------------------------------------------------------------------------------------------------------

    /// <summary>No checked-in configuration holds a key: <c>ApiKey</c> and master keys are empty or a <c>${…}</c> reference only.</summary>
    [Fact]
    public void ConfigFiles_ShouldHoldNoKeyValues()
    {
        var root = LeakText.RepoRoot();
        var files = Directory.EnumerateFiles(Path.Combine(root, "src"), "appsettings*.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains("node_modules"))
            .Concat(Directory.EnumerateFiles(root, "compose*.yml"))
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "deployment"), "compose*.yml"))
            .Append(Path.Combine(root, "deployment", ".env.prod.example"))
            .ToList();
        files.ShouldContain(f => f.EndsWith(".env.prod.example"));
        files.Count(f => f.EndsWith(".json")).ShouldBeGreaterThan(3);

        var problems = files.SelectMany(f => ConfigScan.Problems(Path.GetFileName(f), File.ReadAllText(f)).Select(p => $"{Path.GetRelativePath(root, f)}: {p}")).ToList();

        problems.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("a.json", """{"AgentMapping":{"Profiles":{"x":{"ApiKey":"sk-live-123"}}}}""")]
    [InlineData("a.json", """{"AiKeys":{"MasterKeys":{"k1":"c2VjcmV0"}}}""")]
    [InlineData("compose.yml", "      - UNSHACKLEDWORD_AgentMapping__Profiles__ollama__ApiKey=abc")]
    [InlineData("compose.yml", "      - UNSHACKLEDWORD_AiKeys__MasterKeys__k1=c2VjcmV0")]
    [InlineData(".env.prod.example", "AI_KEYS_MASTER_KEY_K1=c2VjcmV0")]
    [InlineData("compose.yml", "      ANTHROPIC_APIKEY: sk-ant")]
    public void ConfigScan_ShouldReportAValue_WhenAKeyIsWrittenLiterally(string file, string text)
    {
        ConfigScan.Problems(file, text).ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("a.json", """{"AgentMapping":{"Profiles":{"x":{"ApiKey":""}}},"AiKeys":{"MasterKeysFile":""}}""")]
    [InlineData("compose.yml", "      - UNSHACKLEDWORD_AgentMapping__Profiles__ollama__ApiKey=${UNSHACKLEDWORD_AgentMapping__Profiles__ollama__ApiKey:-}")]
    [InlineData("compose.yml", "      - UNSHACKLEDWORD_AiKeys__MasterKeys__k1=${AI_KEYS_MASTER_KEY_K1:-}")]
    [InlineData(".env.prod.example", "UNSHACKLEDWORD_AgentMapping__Profiles__ollama__ApiKey=\nAI_KEYS_MASTER_KEY_K1=")]
    [InlineData("compose.yml", "      # More profiles: __KIND, __MODEL, __APIKEY=<your key>")]
    public void ConfigScan_ShouldAccept_WhenKeysAreEmptyOrReferences(string file, string text)
    {
        ConfigScan.Problems(file, text).ShouldBeEmpty();
    }
}

public static class LeakText
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static string Json(object? value)
    {
        if (value is null or CancellationToken)
        {
            return string.Empty;
        }

        if (value is string s)
        {
            return s;
        }

        try
        {
            return JsonSerializer.Serialize(value, value.GetType(), Web) + " " + value;
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or JsonException)
        {
            return value.ToString() ?? string.Empty;
        }
    }

    /// <summary>Every argument of every call a substitute received (what the code wrote to the store, the admin log, the run row).</summary>
    public static IEnumerable<string> Calls(object substitute) =>
        substitute.ReceivedCalls().SelectMany(c => c.GetArguments().Select(Json).Prepend(c.GetMethodInfo().Name));

    public static string RepoRoot()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "UnshackledWord.slnx")))
        {
            root = Path.GetDirectoryName(root);
        }

        return root ?? throw new InvalidOperationException("UnshackledWord.slnx not found above the test output.");
    }
}

/// <summary>Finds literal key values in configuration text: JSON (<c>ApiKey</c>, <c>MasterKeys:*</c>) and compose/env lines.</summary>
public static partial class ConfigScan
{
    public static IEnumerable<string> Problems(string fileName, string text) =>
        fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? JsonProblems(text) : LineProblems(text);

    private static IEnumerable<string> JsonProblems(string text)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var problems = new List<string>();
        Walk(document.RootElement, string.Empty, false, problems);

        return problems;
    }

    private static void Walk(JsonElement element, string path, bool underMasterKeys, List<string> problems)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var name = property.Name;
                    var child = $"{path}:{name}";
                    var secretName = underMasterKeys || name.Equals("ApiKey", StringComparison.OrdinalIgnoreCase) || name.EndsWith("ApiKey", StringComparison.OrdinalIgnoreCase);
                    if (secretName && property.Value.ValueKind == JsonValueKind.String && !IsEmptyOrReference(property.Value.GetString()))
                    {
                        problems.Add($"{child} has a literal value");
                    }

                    Walk(property.Value, child, underMasterKeys || name.Equals("MasterKeys", StringComparison.OrdinalIgnoreCase), problems);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    Walk(item, path, underMasterKeys, problems);
                }

                break;
        }
    }

    private static IEnumerable<string> LineProblems(string text)
    {
        foreach (var (line, number) in text.Split('\n').Select((l, i) => (l.Trim(), i + 1)))
        {
            if (line.StartsWith('#'))
            {
                continue;
            }

            var match = KeyAssignment().Match(line);
            if (match.Success && !IsEmptyOrReference(match.Groups["value"].Value.Trim().Trim('"', '\'')))
            {
                yield return $"line {number}: {match.Groups["name"].Value} has a literal value";
            }
        }
    }

    private static bool IsEmptyOrReference(string? value) =>
        string.IsNullOrWhiteSpace(value) || (value.StartsWith("${", StringComparison.Ordinal) && value.EndsWith('}'));

    /// <summary><c>…ApiKey=value</c>, <c>…ApiKey: value</c>, <c>…MasterKeys__k1=value</c> and <c>AI_KEYS_MASTER_KEY_K1=value</c> (any key id).</summary>
    [GeneratedRegex(@"(?<name>[A-Za-z0-9_]*(?:API_?KEY|MasterKeys__[a-z0-9]+|MASTER_KEY_K[0-9A-Z]*))\s*[=:]\s*(?<value>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex KeyAssignment();
}

/// <summary>Serilog test sink plus an <see cref="ActivityListener"/> on every source; collects every text a log or trace backend would get.</summary>
public sealed class LeakCapture : IDisposable
{
    /// <summary>The sink is its own object: Serilog disposes sinks with the logger.</summary>
    private sealed class Sink(LeakCapture capture) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => capture.Emit(logEvent);
    }

    private readonly ConcurrentQueue<string> _texts = new();
    private readonly ConcurrentQueue<string> _activityNames = new();
    private readonly ActivityListener _listener;
    private readonly Logger _logger;
    private int _events;

    public LeakCapture()
    {
        // The production setup: the destructuring policy registered next to the Serilog configuration (Program.cs).
        _logger = new LoggerConfiguration().MinimumLevel.Verbose().ProtectAiSecrets().WriteTo.Sink(new Sink(this)).CreateLogger();
        LoggerFactory = new SerilogLoggerFactory(_logger);
        _listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = Record,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public Serilog.ILogger Logger => _logger;

    public ILoggerFactory LoggerFactory { get; }

    public int Events => _events;

    public IReadOnlyCollection<string> ActivityNames => _activityNames;

    public IReadOnlyCollection<string> Texts => _texts;

    private void Emit(LogEvent logEvent)
    {
        Interlocked.Increment(ref _events);
        _texts.Enqueue(logEvent.MessageTemplate.Text);
        _texts.Enqueue(logEvent.RenderMessage());
        foreach (var property in logEvent.Properties)
        {
            _texts.Enqueue($"{property.Key}={property.Value}");
        }

        if (logEvent.Exception is { } exception)
        {
            _texts.Enqueue(exception.ToString());
        }
    }

    private void Record(Activity activity)
    {
        _activityNames.Enqueue(activity.OperationName);
        _texts.Enqueue($"{activity.OperationName} {activity.DisplayName} {activity.StatusDescription}");
        foreach (var tag in activity.TagObjects)
        {
            _texts.Enqueue($"{tag.Key}={tag.Value}");
        }

        foreach (var e in activity.Events)
        {
            _texts.Enqueue(e.Name);
            foreach (var tag in e.Tags)
            {
                _texts.Enqueue($"{tag.Key}={tag.Value}");
            }
        }

        foreach (var item in activity.Baggage)
        {
            _texts.Enqueue($"{item.Key}={item.Value}");
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        LoggerFactory.Dispose();
        _logger.Dispose();
    }
}

/// <summary>A provider that rejects every call with 401 and echoes the key back: in the JSON body, as header text and masked to its tail.</summary>
public sealed class EchoingProvider : HttpMessageHandler
{
    private readonly string _sentinel;
    private int _calls;

    public EchoingProvider(string sentinel)
    {
        _sentinel = sentinel;
    }

    public int Calls => _calls;

    public bool SawKey { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        SawKey |= request.Headers.Any(h => h.Value.Any(v => v.Contains(_sentinel, StringComparison.Ordinal)));
        var body = JsonSerializer.Serialize(new
        {
            error = new
            {
                message = $"Incorrect API key provided: {_sentinel}. You sent 'Authorization: Bearer {_sentinel}' (x-api-key: {_sentinel}, url-encoded {Uri.EscapeDataString(_sentinel + "/")}).",
                type = "invalid_request_error",
                code = "invalid_api_key",
            },
        });

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}

/// <summary>The services of a run and of the key endpoints, built through DI so a logger added to any of them lands in <see cref="LeakCapture"/>.</summary>
public sealed class LeakWorld : IAsyncDisposable
{
    public const string ActiveKeyId = "k2";
    private const string OldKeyId = "k1";
    private const int UserId = 2;

    private readonly ServiceProvider _services;
    private readonly IAgentRunRepository _runs = Substitute.For<IAgentRunRepository>();
    private readonly IAgentStoreRepository _store = Substitute.For<IAgentStoreRepository>();
    private readonly IAgentPackageBuilder _builder = Substitute.For<IAgentPackageBuilder>();
    private readonly IAgentProposalService _proposals = Substitute.For<IAgentProposalService>();
    private readonly IAgentPromptProvider _prompts = Substitute.For<IAgentPromptProvider>();
    private readonly IAdminLogRepository _adminLog = Substitute.For<IAdminLogRepository>();
    private readonly List<MemoryStream> _bodies = [];

    public LeakWorld(string sentinel, string source, LeakCapture capture, HttpMessageHandler provider)
    {
        var settings = new Dictionary<string, string?>
        {
            ["AgentMapping:Profiles:leak:Kind"] = AgentProviderKinds.OpenAi,
            ["AgentMapping:Profiles:leak:BaseUrl"] = "https://api.leak.test/v1",
            ["AgentMapping:Profiles:leak:Model"] = "m",
            ["AgentMapping:Profiles:leak:MaxOutputTokens"] = "1000",
            ["AgentMapping:Profiles:leak:AllowAccountModels"] = "true",
        };
        if (source == AiKeySources.Operator)
        {
            settings["AgentMapping:Profiles:leak:ApiKey"] = sentinel;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var masterKeys = new Dictionary<string, byte[]> { [OldKeyId] = RandomNumberGenerator.GetBytes(32), [ActiveKeyId] = RandomNumberGenerator.GetBytes(32) };
        var options = AiKeyOptions.FromKeys(ActiveKeyId, masterKeys);
        Keys = new InMemoryAiKeys(new AiKeyOwner(UserId, "Max", IsActiveAdmin: true));
        if (source == AiKeySources.Own)
        {
            // stored under the old master key, so the rewrap has a row to re-encrypt
            Keys.Seed(UserId, Profile, AgentProviderKinds.OpenAi, "api.leak.test", AiSecret.From(sentinel), new AiKeyCipher(AiKeyOptions.FromKeys(OldKeyId, masterKeys)));
        }

        Run = new AgentRunRecord
        {
            Id = 1,
            CreatedByUserId = UserId,
            AiUserId = 9,
            KeyUserId = UserId,
            KeySource = source,
            Profile = Profile,
            Model = "m",
            PromptVersion = "greek-v1",
            BibleBookId = 41,
            FromRefId = AgentRange.RefId(41, 1, 1),
            ToRefId = AgentRange.RefId(41, 1, 2),
            Mode = "redo",
            Status = AgentRunStatuses.Queued,
        };
        WireRuns();
        WireBuilder();

        var models = new AgentModelClientFactory(new HttpClient(provider), AgentRetryPolicy.Immediate);
        var services = new ServiceCollection();
        services.AddSingleton(capture.LoggerFactory);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(options);
        services.AddSingleton<AiKeyCipher>();
        services.AddSingleton(_ => AgentProfiles.From(configuration));
        services.AddSingleton<IAiKeyRepository>(Keys);
        services.AddSingleton<IAiKeyRotationRepository>(Keys);
        services.AddSingleton(_adminLog);
        services.AddSingleton<AiKeyService>();
        services.AddSingleton<IAiKeyResolver, AiKeyResolver>();
        services.AddSingleton<AiKeyRotation>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AiKeyProbeLimiter>();
        services.AddSingleton<AiKeyProbe>();
        services.AddSingleton<IAgentModelClientFactory>(models);
        services.AddSingleton<IAgentModelLister>(models);
        services.AddSingleton(_runs);
        services.AddSingleton(_store);
        services.AddSingleton(_builder);
        services.AddSingleton(_proposals);
        services.AddSingleton(_prompts);
        services.AddSingleton<AgentRunExecutor>();
        services.AddSingleton<UnshackledWord.Application.Features.RuntimeSettings.IAgentRunCaps>(UnshackledWord.Application.Features.RuntimeSettings.ProfileOnlyAgentRunCaps.Instance);
        services.AddSingleton<IAgentRunService, AgentRunService>();
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }

    private static string Profile => "leak";

    public AgentRunRecord Run { get; }

    public InMemoryAiKeys Keys { get; }

    public T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    /// <summary>An endpoint with its constructor services from this world and a logged-in caller; the response body goes to a stream we read.</summary>
    public T Endpoint<T>(int userId = UserId) where T : class, IEndpoint
    {
        var parameters = typeof(T).GetConstructors().Single().GetParameters();
        var body = new MemoryStream();
        _bodies.Add(body);

        return Factory.Create<T>(ctx =>
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"));
            ctx.Response.Body = body;
            ctx.RequestServices = _services;
        }, parameters.Select(p => _services.GetRequiredService(p.ParameterType)).ToArray());
    }

    public Task<IReadOnlyList<string>> CallAsync<T>(T endpoint) where T : BaseEndpoint =>
        CallCoreAsync(endpoint, () => (Task)endpoint.GetType().GetMethod("HandleAsync", [typeof(CancellationToken)])!.Invoke(endpoint, [CancellationToken.None])!);

    public Task<IReadOnlyList<string>> CallAsync<T, TRequest>(T endpoint, TRequest request) where T : BaseEndpoint where TRequest : notnull =>
        CallCoreAsync(endpoint, () => (Task)endpoint.GetType().GetMethod("HandleAsync", [typeof(TRequest), typeof(CancellationToken)])!.Invoke(endpoint, [request, CancellationToken.None])!);

    private static async Task<IReadOnlyList<string>> CallCoreAsync(BaseEndpoint endpoint, Func<Task> handle)
    {
        await handle();
        var texts = new List<string>();
        var body = (MemoryStream)endpoint.HttpContext.Response.Body;
        texts.Add(Encoding.UTF8.GetString(body.ToArray()));
        texts.AddRange(endpoint.ValidationFailures.Select(f => $"{f.PropertyName}: {f.ErrorMessage}"));
        if (endpoint.GetType().GetProperty("Response") is { } response)
        {
            texts.Add(LeakText.Json(response.GetValue(endpoint)));
        }

        if (endpoint.HttpContext.Response.StatusCode != StatusCodes.Status204NoContent)
        {
            texts.Count(t => !string.IsNullOrEmpty(t)).ShouldBeGreaterThan(0, $"{endpoint.GetType().FullName} produced no response to check");
        }

        return texts;
    }

    /// <summary>What the code handed to the stores: run status notes, usage, admin log entries, key rows and their failure marks.</summary>
    public IEnumerable<string> Persisted() =>
        new object[] { _runs, _store, _adminLog, _builder, _proposals }.SelectMany(LeakText.Calls).Concat(Keys.Log);

    private void WireRuns()
    {
        _runs.GetRunAsync(1, Arg.Any<CancellationToken>()).Returns(_ => Run);
        _runs.SetRunStatusUnlessCancelledAsync(1, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Run.Status = call.ArgAt<string>(1);
            Run.StatusNote = call.ArgAt<string?>(2);
            return true;
        });
        _runs.When(r => r.SetRunStatusAsync(1, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())).Do(call =>
        {
            Run.Status = call.ArgAt<string>(1);
            Run.StatusNote = call.ArgAt<string?>(2);
        });
        _runs.GetRunStatusAsync(1, Arg.Any<CancellationToken>()).Returns(_ => Run.Status);
    }

    private void WireBuilder()
    {
        var prompt = new AgentPrompt("greek-v1", "greek", new string('p', 400));
        _prompts.Get(Arg.Any<string>()).Returns(prompt);
        _prompts.GetVersion(Arg.Any<string>(), Arg.Any<string>()).Returns(prompt);
        _builder.BuildAsync(Arg.Any<AgentBuildRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var package = new AgentPackageDto { PackageId = Guid.NewGuid().ToString(), Lang = "greek" };
            package.Verses.Add(new AgentVerseDto { V = "v1", Ref = "Mk 1:1" });
            package.Verses.Add(new AgentVerseDto { V = "v2", Ref = "Mk 1:2" });
            var response = new GetAgentPackageResponse { RunId = call.Arg<AgentBuildRequest>().ExistingRunId ?? 0, Stats = new AgentTokenStats { Verses = 2 } };
            response.Packages.Add(new AgentPackageEnvelope { Package = package, EstimatedTokens = 200, FromRefId = Run.FromRefId, ToRefId = Run.ToRefId });
            return (GetAgentPackageResponse?)response;
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        foreach (var body in _bodies)
        {
            await body.DisposeAsync();
        }
    }
}

/// <summary><c>UserAiKeys</c> in memory for one user, as key store and rotation store; every write is logged as text for the leak scan.</summary>
public sealed class InMemoryAiKeys : IAiKeyRepository, IAiKeyRotationRepository
{
    private readonly AiKeyOwner _owner;
    private int _nextId = 1;

    public InMemoryAiKeys(AiKeyOwner owner)
    {
        _owner = owner;
    }

    public List<StoredAiKey> Rows { get; } = [];

    public ConcurrentQueue<string> Log { get; } = new();

    public void Seed(int userId, string profile, string kind, string host, AiSecret key, AiKeyCipher cipher)
    {
        var record = new AiKeyRecord { Id = _nextId++, UserId = userId, Profile = profile, Kind = kind, Host = host, MasterKeyId = string.Empty, Last4 = key.Use(v => v[^4..]), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        var sealedKey = cipher.Encrypt(key, new AiKeyContext(userId, profile, kind, host));
        Rows.Add(new StoredAiKey(With(record, masterKeyId: sealedKey.KeyId), sealedKey));
    }

    private void Write(string what, params object?[] values) => Log.Enqueue($"{what} {string.Join(" | ", values.Select(LeakText.Json))}");

    private static AiKeyRecord With(AiKeyRecord r, string? masterKeyId = null, string? failure = null, bool clearFailure = false, string? models = null, DateTime? checkedAt = null, DateTime? updatedAt = null) => new()
    {
        Id = r.Id,
        UserId = r.UserId,
        Profile = r.Profile,
        Kind = r.Kind,
        Host = r.Host,
        MasterKeyId = masterKeyId ?? r.MasterKeyId,
        Last4 = r.Last4,
        CreatedAt = r.CreatedAt,
        UpdatedAt = updatedAt ?? r.UpdatedAt,
        LastUsedAt = r.LastUsedAt,
        LastFailedAt = failure is null ? (clearFailure ? null : r.LastFailedAt) : DateTime.UtcNow,
        LastFailure = failure ?? (clearFailure ? null : r.LastFailure),
        AccountModelsJson = models ?? r.AccountModelsJson,
        ModelsCheckedAt = checkedAt ?? r.ModelsCheckedAt,
    };

    private int IndexOf(int keyId) => Rows.FindIndex(r => r.Record.Id == keyId);

    public Task<IReadOnlyList<AiKeyRecord>> ListForUserAsync(int userId, CancellationToken token = default) =>
        Task.FromResult<IReadOnlyList<AiKeyRecord>>(Rows.Where(r => r.Record.UserId == userId).Select(r => r.Record).ToList());

    public Task<AiKeyUpsertResult> UpsertAsync(AiKeyUpsert upsert, CancellationToken token = default)
    {
        Write(nameof(UpsertAsync), upsert);
        var replaced = Rows.RemoveAll(r => r.Record.UserId == upsert.UserId && r.Record.Profile == upsert.Profile) > 0;
        var record = new AiKeyRecord
        {
            Id = _nextId++, UserId = upsert.UserId, Profile = upsert.Profile, Kind = upsert.Kind, Host = upsert.Host, MasterKeyId = upsert.Sealed.KeyId,
            Last4 = upsert.Last4, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        Rows.Add(new StoredAiKey(record, upsert.Sealed));
        Write("admin log", AiKeyAudit.SetDetails(upsert.Profile, replaced));

        return Task.FromResult(new AiKeyUpsertResult(record, replaced));
    }

    public Task<bool> DeleteAsync(int userId, string profile, CancellationToken token = default)
    {
        var removed = Rows.RemoveAll(r => r.Record.UserId == userId && r.Record.Profile == profile) > 0;
        if (removed)
        {
            Write("admin log", AiKeyAudit.RemoveDetails(profile));
        }

        return Task.FromResult(removed);
    }

    public Task<StoredAiKey?> GetSealedAsync(int userId, string profile, CancellationToken token = default) =>
        Task.FromResult(Rows.FirstOrDefault(r => r.Record.UserId == userId && r.Record.Profile == profile));

    public Task<AiKeyOwner?> GetOwnerAsync(int userId, CancellationToken token = default) =>
        Task.FromResult(userId == _owner.UserId ? _owner : null);

    public Task<DateTime?> GetUpdatedAtAsync(int keyId, CancellationToken token = default) =>
        Task.FromResult(IndexOf(keyId) is >= 0 and var i ? Rows[i].Record.UpdatedAt : (DateTime?)null);

    public Task MarkUsedAsync(int keyId, DateTime updatedAt, CancellationToken token = default)
    {
        Write(nameof(MarkUsedAsync), keyId, updatedAt);
        if (IndexOf(keyId) is >= 0 and var i)
        {
            Rows[i] = Rows[i] with { Record = With(Rows[i].Record, clearFailure: true) };
        }

        return Task.CompletedTask;
    }

    public Task MarkFailedAsync(int keyId, DateTime updatedAt, string failure, CancellationToken token = default)
    {
        Write(nameof(MarkFailedAsync), keyId, updatedAt, failure);
        if (IndexOf(keyId) is >= 0 and var i)
        {
            Rows[i] = Rows[i] with { Record = With(Rows[i].Record, failure: failure) };
        }

        return Task.CompletedTask;
    }

    public Task<DateTime?> SetAccountModelsAsync(int keyId, DateTime updatedAt, string modelsJson, CancellationToken token = default)
    {
        Write(nameof(SetAccountModelsAsync), keyId, modelsJson);
        if (IndexOf(keyId) is not (>= 0 and var i))
        {
            return Task.FromResult<DateTime?>(null);
        }

        var now = DateTime.UtcNow;
        Rows[i] = Rows[i] with { Record = With(Rows[i].Record, models: modelsJson, checkedAt: now) };
        return Task.FromResult<DateTime?>(now);
    }

    public Task<IReadOnlyList<AiKeyMasterKeyCount>> CountByMasterKeyAsync(CancellationToken token = default) =>
        Task.FromResult<IReadOnlyList<AiKeyMasterKeyCount>>(Rows.GroupBy(r => r.Sealed.KeyId).Select(g => new AiKeyMasterKeyCount(g.Key, g.Count())).ToList());

    public Task<IReadOnlyList<AiKeyHolderRow>> ListHoldersAsync(CancellationToken token = default) =>
        Task.FromResult<IReadOnlyList<AiKeyHolderRow>>(Rows.Select(r => new AiKeyHolderRow(r.Record.UserId, _owner.DisplayName, r.Record.Profile, r.Sealed.KeyId)).ToList());

    public Task<IReadOnlyList<StoredAiKey>> ListSealedNotOnAsync(string activeKeyId, int afterId, int limit, CancellationToken token = default) =>
        Task.FromResult<IReadOnlyList<StoredAiKey>>(Rows.Where(r => r.Sealed.KeyId != activeKeyId && r.Record.Id > afterId).OrderBy(r => r.Record.Id).Take(limit).ToList());

    public Task<int> RewrapBatchAsync(IReadOnlyList<AiKeyRewrap> batch, CancellationToken token = default)
    {
        var written = 0;
        foreach (var rewrap in batch)
        {
            Write(nameof(RewrapBatchAsync), rewrap.Id, rewrap.OldKeyId, rewrap.Sealed.KeyId);
            if (IndexOf(rewrap.Id) is >= 0 and var i && Rows[i].Sealed.KeyId == rewrap.OldKeyId)
            {
                Rows[i] = new StoredAiKey(With(Rows[i].Record, masterKeyId: rewrap.Sealed.KeyId), rewrap.Sealed);
                written++;
            }
        }

        return Task.FromResult(written);
    }
}
