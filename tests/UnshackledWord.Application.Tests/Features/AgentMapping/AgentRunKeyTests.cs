using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Application.Tests.Features.AgentMapping;

/// <summary>Roadmap 0032.6: the per-package key handling the three executors share.</summary>
public class AgentRunKeyTests
{
    private readonly IAiKeyResolver _keys = Substitute.For<IAiKeyResolver>();
    private readonly IAgentModelClientFactory _clients = Substitute.For<IAgentModelClientFactory>();
    private readonly ManualTime _time = new();
    private readonly AgentProfile _profile = new() { Name = "ollama", Kind = AgentProviderKinds.Ollama, BaseUrl = "https://ollama.com", Model = "m" };
    private readonly AgentRunRecord _run = new() { Profile = "ollama", Model = "m", KeyUserId = 3, KeySource = AiKeySources.Own };

    private readonly AiCredential _credential =
        AiCredential.Own(AiSecret.From("own-key-of-user-3-abcdef"), 3, 9, new DateTime(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc));

    private async Task<AgentRunKey> KeyAsync()
    {
        _keys.ResolveAsync(3, AiKeySources.Own, _profile, Arg.Any<CancellationToken>()).Returns(new AiKeyResolution(_credential, null));
        var (key, error) = await AgentRunKey.ResolveAsync(_keys, _clients, _profile, _run, _time, TestContext.Current.CancellationToken);
        error.ShouldBeNull();
        return key!;
    }

    [Fact]
    public async Task NoKey_ReturnsTheResolverNote_AndBuildsNoClient()
    {
        _keys.ResolveAsync(3, AiKeySources.Own, _profile, Arg.Any<CancellationToken>()).Returns(AiKeyResolution.Fail("Kein API-Schlüssel von Max für Profil ollama."));

        var (key, error) = await AgentRunKey.ResolveAsync(_keys, _clients, _profile, _run, _time, TestContext.Current.CancellationToken);

        key.ShouldBeNull();
        error.ShouldBe("Kein API-Schlüssel von Max für Profil ollama.");
        _clients.DidNotReceive().Create(Arg.Any<AgentProfile>(), Arg.Any<AiCredential>());
    }

    [Fact]
    public async Task LastUsedAt_IsWrittenAtMostOnceAMinute()
    {
        var key = await KeyAsync();

        await key.SucceededAsync(TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromSeconds(59));
        await key.SucceededAsync(TestContext.Current.CancellationToken);
        await _keys.Received(1).MarkUsedAsync(_credential, Arg.Any<CancellationToken>());

        _time.Advance(TimeSpan.FromSeconds(2));
        await key.SucceededAsync(TestContext.Current.CancellationToken);
        await _keys.Received(2).MarkUsedAsync(_credential, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReplacedKey_SwapsCredentialAndClient_AndTheNextSuccessIsMarkedAtOnce()
    {
        var replaced = AiCredential.Own(AiSecret.From("new-key-of-user-3-ghijklm"), 3, 9, new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc));
        var newClient = Substitute.For<IAgentModelClient>();
        _clients.Create(_profile, replaced).Returns(newClient);
        var key = await KeyAsync();
        await key.SucceededAsync(TestContext.Current.CancellationToken);
        _keys.StillValidAsync(_credential, _profile, Arg.Any<CancellationToken>()).Returns(AiKeyValidity.Replaced);
        _keys.ResolveAsync(3, AiKeySources.Own, _profile, Arg.Any<CancellationToken>()).Returns(new AiKeyResolution(replaced, null));

        (await key.CheckAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
        await key.SucceededAsync(TestContext.Current.CancellationToken);

        key.Credential.ShouldBeSameAs(replaced);
        key.Client.ShouldBeSameAs(newClient);
        await _keys.Received(1).MarkUsedAsync(replaced, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InvalidKey_ReturnsItsNote()
    {
        var key = await KeyAsync();
        _keys.StillValidAsync(_credential, _profile, Arg.Any<CancellationToken>()).Returns(AiKeyValidity.Invalid("Schlüssel entfernt"));

        (await key.CheckAsync(TestContext.Current.CancellationToken)).ShouldBe("Schlüssel entfernt");
    }

    [Fact]
    public async Task Rejected_HandsTheHttpStatusToTheResolver()
    {
        var key = await KeyAsync();
        _keys.RejectedAsync(_credential, _profile, 403, Arg.Any<CancellationToken>()).Returns("abgelehnt (HTTP 403)");

        var note = await key.RejectedAsync(new AgentModelException(AgentModelErrorKind.Auth, "HTTP 403: no", statusCode: 403), TestContext.Current.CancellationToken);

        note.ShouldBe("abgelehnt (HTTP 403)");
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
