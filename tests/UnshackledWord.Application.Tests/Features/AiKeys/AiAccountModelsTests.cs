using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Application.Tests.Features.AiKeys;

/// <summary>Roadmap 0032.7: account models next to the curated ones; only flat-rate ollama with an own key may run an uncurated tag.</summary>
public class AiAccountModelsTests
{
    private static AgentProfile Ollama(bool allow = true) => new()
    {
        Name = "ollama",
        Kind = AgentProviderKinds.Ollama,
        BaseUrl = "https://ollama.com",
        Model = "gemma4:31b",
        AllowAccountModels = allow,
        Models =
        [
            new AgentModelSettings { Tag = "gemma4:31b" },
            new AgentModelSettings { Tag = "mistral-large-4" },
            new AgentModelSettings { Tag = "kimi-k3.1-pro" },
        ],
    };

    [Fact]
    public void ConfiguredTags_ShouldListTheDefaultFirst_WithoutDuplicates()
    {
        AiAccountModels.ConfiguredTags(Ollama()).ShouldBe(["gemma4:31b", "mistral-large-4", "kimi-k3.1-pro"]);
    }

    [Theory]
    [InlineData("mistral-large-4", "mistral-large-4", true)]
    [InlineData("mistral-large-4", "mistral-large-4:latest", true)]
    [InlineData("gemma4:31b", "gemma4:latest", false)]
    [InlineData("kimi-k3.1-pro", "kimi-k3.1", false)]
    public void Matches_ShouldAcceptTheImplicitLatest_OnlyForABareTag(string configured, string account, bool expected)
    {
        AiAccountModels.Matches(configured, account).ShouldBe(expected);
    }

    [Fact]
    public void MissingAndExtra_ShouldSplitTheAccountList_IntoLackingCuratedTagsAndFurtherModels()
    {
        IReadOnlyList<string> account = ["gemma4:31b", "mistral-large-4:latest", "qwen9:32b", "llama5:70b"];

        AiAccountModels.Missing(Ollama(), account).ShouldBe(["kimi-k3.1-pro"]);
        AiAccountModels.Extra(Ollama(), account).ShouldBe(["qwen9:32b", "llama5:70b"]);
        AiAccountModels.Extra(Ollama(allow: false), account).ShouldBeEmpty("without AllowAccountModels the dialog shows curated models only");
    }

    [Theory]
    [InlineData("gemma4:31b", AiKeySources.Operator, true, true)]
    [InlineData("mistral-large-4", null, true, true)]
    [InlineData("qwen9:32b", AiKeySources.Own, true, true)]
    [InlineData("qwen9:32b", AiKeySources.Operator, true, false)]
    [InlineData("qwen9:32b", AiKeySources.Own, false, false)]
    [InlineData("llama5:70b", AiKeySources.Own, true, false)]
    public void IsAvailable_ShouldAllowCuratedModelsAlways_AndAccountModelsOnlyOnTheOwnKey(string model, string? source, bool allow, bool expected)
    {
        AiAccountModels.IsAvailable(Ollama(allow), model, source, ["qwen9:32b"]).ShouldBe(expected);
    }

    [Fact]
    public void Clean_ShouldTrimSortDedupe_AndCapAtMaxTags()
    {
        AiAccountModels.Clean([" b ", "a", "b", "", null]).ShouldBe(["a", "b"]);
        AiAccountModels.Clean(Enumerable.Range(0, 700).Select(i => $"m{i:000}")).Count.ShouldBe(AiAccountModels.MaxTags);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("not json", null)]
    [InlineData("""["b","a"]""", "a,b")]
    public void FromJson_ShouldReadTheStoredArray_AndTreatUnreadableAsNeverTested(string? json, string? expected)
    {
        var tags = AiAccountModels.FromJson(json);

        (tags is null ? null : string.Join(',', tags)).ShouldBe(expected);
    }

    [Fact]
    public void Validate_ShouldRefuseAllowAccountModels_OnAPricedProvider()
    {
        var profiles = new AgentProfiles
        {
            Items = [new AgentProfile { Name = "claude", Kind = AgentProviderKinds.Anthropic, BaseUrl = "https://api.anthropic.com", Model = "m", AllowAccountModels = true }],
        };

        profiles.Validate().ShouldContain(e => e.Contains("AllowAccountModels is for ollama profiles only"));
        new AgentProfiles { Items = [Ollama()] }.Validate().ShouldNotContain(e => e.Contains("AllowAccountModels"));
    }
}

public class AiKeyProbeLimiterTests
{
    [Fact]
    public void TryAcquire_ShouldRefuseAfterThePermitLimit_PerUser_UntilTheWindowPassed()
    {
        var time = new ManualTime();
        var limiter = new AiKeyProbeLimiter(time);

        Enumerable.Range(0, AiKeyProbeLimiter.PermitLimit).All(_ => limiter.TryAcquire(1)).ShouldBeTrue();
        limiter.TryAcquire(1).ShouldBeFalse();
        limiter.TryAcquire(2).ShouldBeTrue("the limit is per user");

        time.Advance(AiKeyProbeLimiter.Window);
        limiter.TryAcquire(1).ShouldBeTrue();
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
