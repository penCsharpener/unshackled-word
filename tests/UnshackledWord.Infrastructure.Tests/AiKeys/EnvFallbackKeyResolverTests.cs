using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;
using UnshackledWord.Infrastructure.AiKeys;

namespace UnshackledWord.Infrastructure.Tests.AiKeys;

/// <summary>Roadmap 0032.8: key source of the AgentWorker (stored key of --user first, env var only as fallback).</summary>
public class EnvFallbackKeyResolverTests
{
    private const string EnvName = "AGENTWORKER_API_KEY";

    private readonly IAiKeyResolver _inner = Substitute.For<IAiKeyResolver>();
    private readonly AgentProfile _profile = new() { Name = "ollama", Kind = AgentProviderKinds.Ollama, BaseUrl = "https://ollama.com", Model = "m" };

    private EnvFallbackKeyResolver Resolver(string? envKey) => new(_inner, envKey, EnvName);

    [Fact]
    public async Task StoredKey_WinsOverEnv()
    {
        _inner.StatusAsync(4, _profile, Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Ok);
        var own = AiCredential.Own(AiSecret.From("stored-key-of-user-4"), 4, 1, DateTime.UtcNow);
        _inner.ResolveAsync(4, AiKeySources.Own, _profile, Arg.Any<CancellationToken>()).Returns(new AiKeyResolution(own, null));
        var resolver = Resolver("env-key-value");

        (await resolver.StatusAsync(4, _profile)).ShouldBe(AiKeyStatus.Ok);
        (await resolver.ResolveAsync(4, AiKeySources.Own, _profile)).Credential.ShouldBeSameAs(own);
    }

    [Theory]
    [InlineData(AiKeyStatus.Missing)]
    [InlineData(AiKeyStatus.StorageDisabled)]
    public async Task NoStoredKey_UsesEnv(AiKeyStatus innerStatus)
    {
        _inner.StatusAsync(4, _profile, Arg.Any<CancellationToken>()).Returns(innerStatus);
        var resolver = Resolver("env-key-value");

        (await resolver.StatusAsync(4, _profile)).ShouldBe(AiKeyStatus.Operator);
        var resolution = await resolver.ResolveAsync(4, AiKeySources.Operator, _profile);

        resolution.Credential.ShouldNotBeNull();
        resolution.Credential.UserId.ShouldBe(4);
        resolution.Credential.Secret!.Use(k => k).ShouldBe("env-key-value");
        (await resolver.StillValidAsync(resolution.Credential, _profile)).Kind.ShouldBe(AiKeyValidityKind.Valid);
        await _inner.DidNotReceive().StillValidAsync(Arg.Any<AiCredential>(), Arg.Any<AgentProfile>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(AiKeyStatus.Rejected)]
    [InlineData(AiKeyStatus.Unreadable)]
    [InlineData(AiKeyStatus.HostChanged)]
    public async Task BrokenStoredKey_DoesNotFallBackToEnv(AiKeyStatus innerStatus)
    {
        _inner.StatusAsync(4, _profile, Arg.Any<CancellationToken>()).Returns(innerStatus);

        (await Resolver("env-key-value").StatusAsync(4, _profile)).ShouldBe(innerStatus);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Neither_StaysMissing_AndMessageNamesBoth(string? envKey)
    {
        _inner.StatusAsync(4, _profile, Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Missing);
        var resolver = Resolver(envKey);

        resolver.HasEnvKey.ShouldBeFalse();
        (await resolver.StatusAsync(4, _profile)).ShouldBe(AiKeyStatus.Missing);
        var message = EnvFallbackKeyResolver.NoKeyMessage(EnvName, 4, "ollama");
        message.ShouldContain("stored key");
        message.ShouldContain(EnvName);
    }

    [Fact]
    public async Task RejectedEnvKey_NamesTheVariable_NotTheKey()
    {
        _inner.StatusAsync(4, _profile, Arg.Any<CancellationToken>()).Returns(AiKeyStatus.Missing);
        var resolver = Resolver("env-key-value");
        var credential = (await resolver.ResolveAsync(4, AiKeySources.Operator, _profile)).Credential!;

        var note = await resolver.RejectedAsync(credential, _profile, 401);

        note.ShouldContain(EnvName);
        note.ShouldNotContain("env-key-value");
    }
}
