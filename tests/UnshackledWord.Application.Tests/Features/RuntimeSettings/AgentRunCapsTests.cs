using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Tests.Features.AgentMapping;

namespace UnshackledWord.Application.Tests.Features.RuntimeSettings;

/// <summary>The token cap of a new run: request, then the Admin setting AgentMaxTokensPerRun, then the profile.</summary>
public class AgentRunCapsTests
{
    private static readonly AgentProfile Profile = AgentProfiles.From(new TestConfiguration(new Dictionary<string, string?>
    {
        ["AgentMapping:Profiles:p:Kind"] = "ollama",
        ["AgentMapping:Profiles:p:Model"] = "m",
        ["AgentMapping:Profiles:p:MaxTokensPerRun"] = "1500000",
    })).Find("p")!;

    private static AgentRunCaps Caps(string? stored)
    {
        var settings = Substitute.For<IAppSettingsRepository>();
        settings.GetAsync(AppSettingKeys.AgentMaxTokensPerRun, Arg.Any<CancellationToken>())
            .Returns(stored is null ? null : new AppSettingRecord { Key = AppSettingKeys.AgentMaxTokensPerRun, Value = stored, UpdatedAt = DateTimeOffset.UtcNow, UpdatedByUserId = 1 });

        return new AgentRunCaps(settings);
    }

    [Fact]
    public async Task WithoutSetting_TheProfileCapApplies() =>
        (await Caps(null).MaxTokensAsync(Profile, "m", null, TestContext.Current.CancellationToken)).ShouldBe(1_500_000);

    [Fact]
    public async Task TheSetting_ReplacesTheProfileCap() =>
        (await Caps("1000000000").MaxTokensAsync(Profile, "m", null, TestContext.Current.CancellationToken)).ShouldBe(1_000_000_000);

    [Fact]
    public async Task TheRequestCap_WinsOverTheSetting() =>
        (await Caps("1000000000").MaxTokensAsync(Profile, "m", 5000, TestContext.Current.CancellationToken)).ShouldBe(5000);

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1000000000001")]
    [InlineData("abc")]
    public async Task AnInvalidStoredValue_IsIgnored(string stored) =>
        (await Caps(stored).MaxTokensAsync(Profile, "m", null, TestContext.Current.CancellationToken)).ShouldBe(1_500_000);

    [Fact]
    public void Bounds()
    {
        AgentTokenCap.IsValid(1).ShouldBeTrue();
        AgentTokenCap.IsValid(AgentTokenCap.Max).ShouldBeTrue();
        AgentTokenCap.IsValid(AgentTokenCap.Max + 1).ShouldBeFalse();
        AgentTokenCap.IsValid(0).ShouldBeFalse();
        AgentTokenCap.Format(1_000_000_000).ShouldBe("1000000000");
    }
}
