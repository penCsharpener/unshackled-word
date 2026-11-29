using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Infrastructure.AgentModels;
using UnshackledWord.Infrastructure.AiKeys;
using UnshackledWord.Infrastructure.Tests.AgentModels;

namespace UnshackledWord.Infrastructure.Tests.AiKeys;

/// <summary>
/// Roadmap 0032.7: the key test resolves the own key like a run, lists the account's models through the run adapter (FakeHttp only, never a real
/// provider), stores them, and names the configured tags the account lacks. The key never reaches a log, a message or the response.
/// </summary>
public class AiKeyProbeTests
{
    private const int UserId = 2;
    private const string OwnKey = "own-key-of-the-user-1234";
    private static readonly DateTime UpdatedAt = new(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime CheckedAt = new(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);

    private static readonly AiKeyOptions Options =
        AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) });

    private readonly IAiKeyRepository _repository = Substitute.For<IAiKeyRepository>();
    private readonly FakeHttp _http = new();
    private readonly CapturingLogger _logger = new();
    private readonly AiKeyProbeLimiter _limiter = new(TimeProvider.System);

    public AiKeyProbeTests()
    {
        _repository.GetOwnerAsync(UserId, Arg.Any<CancellationToken>()).Returns(new AiKeyOwner(UserId, "Max", false));
        _repository.SetAccountModelsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(CheckedAt);
    }

    private static AgentProfiles Profiles() => new()
    {
        Items =
        [
            new AgentProfile
            {
                Name = "ollama",
                Kind = AgentProviderKinds.Ollama,
                BaseUrl = "https://ollama.com",
                Model = "gemma4:31b",
                AllowAccountModels = true,
                OperatorKey = AiSecret.From("operator-key-from-env-5678"),
                Models = [new AgentModelSettings { Tag = "gemma4:31b" }, new AgentModelSettings { Tag = "glm-5.3-flash" }, new AgentModelSettings { Tag = "mistral-large-4" }],
            },
            new AgentProfile { Name = "local", Kind = AgentProviderKinds.Ollama, BaseUrl = "http://localhost:11434", Model = "m" },
        ],
    };

    private AiKeyProbe Probe()
    {
        var profiles = Profiles();
        var cipher = new AiKeyCipher(Options);
        var resolver = new AiKeyResolver(_repository, Options, cipher);
        var service = new AiKeyService(_repository, Options, profiles, cipher);
        return new AiKeyProbe(service, resolver, _repository, new AgentModelClientFactory(_http.Client(), AgentRetryPolicy.Immediate), _limiter, _logger);
    }

    private void Store(string? failure = null)
    {
        var row = new AiKeyRecord
        {
            Id = 12,
            UserId = UserId,
            Profile = "ollama",
            Kind = AgentProviderKinds.Ollama,
            Host = "ollama.com",
            MasterKeyId = "k1",
            Last4 = "1234",
            UpdatedAt = UpdatedAt,
            LastFailure = failure,
        };
        var sealedKey = new AiKeyCipher(Options).Encrypt(AiSecret.From(OwnKey), new AiKeyContext(UserId, row.Profile, row.Kind, row.Host));
        _repository.GetSealedAsync(UserId, "ollama", Arg.Any<CancellationToken>()).Returns(new StoredAiKey(row, sealedKey));
    }

    [Fact]
    public async Task Test_ShouldReturnOk_StoreTheAccountModels_AndNameTheMissingConfiguredTags()
    {
        Store();
        _http.Ok("""{"models":[{"name":"gemma4:31b"},{"name":"mistral-large-4:latest"},{"name":"qwen9:32b"}]}""");

        var result = await Probe().TestAsync(UserId, "ollama", TestContext.Current.CancellationToken);

        result.Outcome.ShouldBe(AiKeyProbeOutcome.Tested);
        var response = result.Response!;
        response.Ok.ShouldBeTrue();
        response.Status.ShouldBe(AiKeyTestStatuses.Ok);
        response.Models.ShouldBe(["gemma4:31b", "mistral-large-4:latest", "qwen9:32b"]);
        response.ConfiguredTags.ShouldBe(["gemma4:31b", "glm-5.3-flash", "mistral-large-4"]);
        response.MissingConfiguredTags.ShouldBe(["glm-5.3-flash"]);
        response.AccountModels.ShouldBe(["qwen9:32b"]);
        response.ModelsCheckedAt.ShouldBe(CheckedAt);
        _http.Requests.Single().Headers["Authorization"].ShouldBe($"Bearer {OwnKey}", "the own key, never the operator key");
        await _repository.Received(1).SetAccountModelsAsync(12, UpdatedAt, """["gemma4:31b","mistral-large-4:latest","qwen9:32b"]""", Arg.Any<CancellationToken>());
        _logger.Messages.ShouldContain(m => m.Contains("ollama") && m.Contains("ok"));
        _logger.Messages.ShouldNotContain(m => m.Contains(OwnKey));
    }

    [Fact]
    public async Task Test_ShouldMarkTheRowRejected_OnHttp401_AndNotStoreModels()
    {
        Store();
        _http.Add(HttpStatusCode.Unauthorized, $$"""{"error":"bad key {{OwnKey}}"}""");

        var response = (await Probe().TestAsync(UserId, "ollama", TestContext.Current.CancellationToken)).Response!;

        response.Ok.ShouldBeFalse();
        response.Status.ShouldBe(AiKeyTestStatuses.Rejected);
        response.Message!.ShouldContain("abgelehnt (HTTP 401)");
        response.Message.ShouldNotContain(OwnKey);
        await _repository.Received(1).MarkFailedAsync(12, UpdatedAt, AiKeyFailures.Rejected, Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().SetAccountModelsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Test_ShouldRetestARejectedKey_SoAWorkingKeyClearsTheMark()
    {
        Store(AiKeyFailures.Rejected);
        _http.Ok("""{"models":[{"name":"gemma4:31b"}]}""");

        var response = (await Probe().TestAsync(UserId, "ollama", TestContext.Current.CancellationToken)).Response!;

        response.Status.ShouldBe(AiKeyTestStatuses.Ok);
        await _repository.Received(1).SetAccountModelsAsync(12, UpdatedAt, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Test_ShouldBeUnreachable_WithARedactedMessage_WhenTheProviderFails()
    {
        Store();
        _http.Add(HttpStatusCode.BadGateway, $"upstream down for {OwnKey}");

        var response = (await Probe().TestAsync(UserId, "ollama", TestContext.Current.CancellationToken)).Response!;

        response.Status.ShouldBe(AiKeyTestStatuses.Unreachable);
        response.Message!.ShouldContain("HTTP 502");
        response.Message.ShouldNotContain(OwnKey);
        _http.Requests.Count.ShouldBe(1, "no retry");
        await _repository.DidNotReceive().MarkFailedAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("nope", AiKeyProbeOutcome.UnknownProfile)]
    [InlineData("local", AiKeyProbeOutcome.KeyNotRequired)]
    [InlineData("ollama", AiKeyProbeOutcome.NoKey)]
    public async Task Test_ShouldCallNoProvider_ForAnUnknownOrKeylessProfile_OrWithoutOwnKey(string profile, AiKeyProbeOutcome expected)
    {
        var result = await Probe().TestAsync(UserId, profile, TestContext.Current.CancellationToken);

        result.Outcome.ShouldBe(expected);
        _http.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Test_ShouldRefuseAfterThePerUserLimit_WithoutCallingTheProvider()
    {
        Store();
        for (var i = 0; i < AiKeyProbeLimiter.PermitLimit; i++)
        {
            _http.Ok("""{"models":[]}""");
            (await Probe().TestAsync(UserId, "ollama", TestContext.Current.CancellationToken)).Outcome.ShouldBe(AiKeyProbeOutcome.Tested);
        }

        var refused = await Probe().TestAsync(UserId, "ollama", TestContext.Current.CancellationToken);

        refused.Outcome.ShouldBe(AiKeyProbeOutcome.TooManyRequests);
        _http.Requests.Count.ShouldBe(AiKeyProbeLimiter.PermitLimit);
    }

    private sealed class CapturingLogger : ILogger<AiKeyProbe>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
