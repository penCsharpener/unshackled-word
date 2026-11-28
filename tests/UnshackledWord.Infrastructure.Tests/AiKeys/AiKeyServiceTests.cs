using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.Tests.AiKeys;

public class AiKeyServiceTests
{
    private readonly IAiKeyRepository _repository = Substitute.For<IAiKeyRepository>();

    private static AgentProfiles Profiles() => AgentProfiles.From(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["AgentMapping:Profiles:ollama:Kind"] = "ollama",
        ["AgentMapping:Profiles:ollama:Model"] = "gemma4:31b",
        ["AgentMapping:Profiles:local:Kind"] = "ollama",
        ["AgentMapping:Profiles:local:BaseUrl"] = "http://localhost:11434",
        ["AgentMapping:Profiles:local:Model"] = "gemma4:31b",
    }).Build());

    [Fact]
    public async Task List_WithoutStoredKey_ShowsTheProfileAsRequiredAndMissing()
    {
        _repository.ListForUserAsync(3, Arg.Any<CancellationToken>()).Returns([]);
        var service = new AiKeyService(_repository, AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) }), Profiles());

        var result = await service.ListAsync(3, TestContext.Current.CancellationToken);

        result.StorageEnabled.ShouldBeTrue();
        result.Items.Select(i => i.Profile).ShouldBe(["local", "ollama"]);
        var ollama = result.Items.Single(i => i.Profile == "ollama");
        ollama.Host.ShouldBe("ollama.com");
        ollama.KeyRequired.ShouldBeTrue();
        ollama.HasKey.ShouldBeFalse();
        ollama.Last4.ShouldBeNull();
        result.Items.Single(i => i.Profile == "local").KeyRequired.ShouldBeFalse();
    }

    [Fact]
    public async Task List_WithStoredKey_ShowsItsMetadata_AndStorageDisabledIsReported()
    {
        var created = new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
        _repository.ListForUserAsync(3, Arg.Any<CancellationToken>()).Returns([
            new AiKeyRecord { Id = 1, UserId = 3, Profile = "ollama", Kind = "ollama", Host = "ollama.com", MasterKeyId = "k1", Last4 = "9f3a", CreatedAt = created, UpdatedAt = created, LastFailure = "unreadable" },
        ]);
        var service = new AiKeyService(_repository, AiKeyOptions.Disabled, Profiles());

        var result = await service.ListAsync(3, TestContext.Current.CancellationToken);

        result.StorageEnabled.ShouldBeFalse();
        var ollama = result.Items.Single(i => i.Profile == "ollama");
        ollama.HasKey.ShouldBeTrue();
        ollama.Last4.ShouldBe("9f3a");
        ollama.CreatedAt.ShouldBe(created);
        ollama.LastFailure.ShouldBe("unreadable");
    }
}
