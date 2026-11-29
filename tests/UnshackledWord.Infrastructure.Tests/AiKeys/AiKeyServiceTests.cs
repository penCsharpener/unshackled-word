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

    private static AiKeyOptions Enabled() =>
        AiKeyOptions.FromKeys("k1", new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32) });

    private AiKeyService Service(AiKeyOptions options) => new(_repository, options, Profiles(), new AiKeyCipher(options));

    private static AiKeyRecord Row(string profile, string last4) =>
        new() { Id = 1, UserId = 3, Profile = profile, Kind = "ollama", Host = "ollama.com", MasterKeyId = "k1", Last4 = last4, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };

    [Fact]
    public async Task List_WithoutStoredKey_ShowsTheProfileAsRequiredAndMissing()
    {
        _repository.ListForUserAsync(3, Arg.Any<CancellationToken>()).Returns([]);
        var service = Service(Enabled());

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
        var service = Service(AiKeyOptions.Disabled);

        var result = await service.ListAsync(3, TestContext.Current.CancellationToken);

        result.StorageEnabled.ShouldBeFalse();
        var ollama = result.Items.Single(i => i.Profile == "ollama");
        ollama.HasKey.ShouldBeTrue();
        ollama.Last4.ShouldBe("9f3a");
        ollama.CreatedAt.ShouldBe(created);
        ollama.LastFailure.ShouldBe("unreadable");
    }

    [Fact]
    public async Task Set_StorageDisabled_ReturnsStorageDisabled_AndStoresNothing()
    {
        var result = await Service(AiKeyOptions.Disabled).SetAsync(3, "ollama", AiSecret.From("test-key-0123456789abcdef"), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(AiKeySetStatus.StorageDisabled);
        await _repository.DidNotReceiveWithAnyArgs().UpsertAsync(default!, default);
    }

    [Fact]
    public async Task Set_UnknownProfile_AndKeylessProfile_AreRejected()
    {
        var service = Service(Enabled());

        (await service.SetAsync(3, "nope", AiSecret.From("test-key-0123456789abcdef"), TestContext.Current.CancellationToken)).Status.ShouldBe(AiKeySetStatus.UnknownProfile);
        (await service.SetAsync(3, "local", AiSecret.From("test-key-0123456789abcdef"), TestContext.Current.CancellationToken)).Status.ShouldBe(AiKeySetStatus.KeyNotRequired);
        await _repository.DidNotReceiveWithAnyArgs().UpsertAsync(default!, default);
    }

    [Fact]
    public async Task Set_StoresOnlyCiphertext_WithLowerCaseProfileHostAndLast4_AndReturnsNoKey()
    {
        const string plain = "test-key-0123456789abcdef";
        AiKeyUpsert? seen = null;
        _repository.UpsertAsync(Arg.Do<AiKeyUpsert>(u => seen = u), Arg.Any<CancellationToken>())
            .Returns(call => new AiKeyUpsertResult(Row("ollama", "cdef"), false));
        var options = Enabled();
        var service = new AiKeyService(_repository, options, Profiles(), new AiKeyCipher(options));

        var result = await service.SetAsync(3, "Ollama", AiSecret.From(plain), TestContext.Current.CancellationToken);

        result.Status.ShouldBe(AiKeySetStatus.Ok);
        result.Item!.HasKey.ShouldBeTrue();
        result.Item.Last4.ShouldBe("cdef");
        seen!.Profile.ShouldBe("ollama");
        seen.Host.ShouldBe("ollama.com");
        seen.Last4.ShouldBe("cdef");
        seen.Sealed.KeyId.ShouldBe("k1");
        System.Text.Encoding.UTF8.GetString(seen.Sealed.Ciphertext).ShouldNotContain("0123456789");
        new AiKeyCipher(options).Decrypt(seen.Sealed, new AiKeyContext(3, "ollama", "ollama", "ollama.com")).Use(v => v).ShouldBe(plain);
    }

    [Fact]
    public async Task Set_Twice_ProducesDifferentNonceAndCiphertext()
    {
        var seen = new List<AiKeyUpsert>();
        _repository.UpsertAsync(Arg.Do<AiKeyUpsert>(seen.Add), Arg.Any<CancellationToken>())
            .Returns(call => new AiKeyUpsertResult(Row("ollama", "cdef"), seen.Count > 1));
        var service = Service(Enabled());

        await service.SetAsync(3, "ollama", AiSecret.From("test-key-0123456789abcdef"), TestContext.Current.CancellationToken);
        await service.SetAsync(3, "ollama", AiSecret.From("test-key-0123456789abcdef"), TestContext.Current.CancellationToken);

        seen[0].Sealed.Nonce.ShouldNotBe(seen[1].Sealed.Nonce);
        seen[0].Sealed.Ciphertext.ShouldNotBe(seen[1].Sealed.Ciphertext);
    }

    [Fact]
    public void AuditDetails_ContainProfileAndFlagOnly()
    {
        AiKeyAudit.SetDetails("ollama", true).ShouldBe("""{"profile":"ollama","replaced":true}""");
        AiKeyAudit.RemoveDetails("ollama").ShouldBe("""{"profile":"ollama"}""");
    }

    [Fact]
    public async Task Remove_DelegatesWithLowerCaseProfile_AndReportsMissing()
    {
        _repository.DeleteAsync(3, "ollama", Arg.Any<CancellationToken>()).Returns(true);
        var service = Service(Enabled());

        (await service.RemoveAsync(3, "Ollama", TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await service.RemoveAsync(3, "other", TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("test-key-0123456789abcdef", true)]
    [InlineData("has space in the middle of it", false)]
    [InlineData("tab\tinside-0123456789", false)]
    [InlineData("new\nline-0123456789abc", false)]
    public void Limits_RejectWhitespace(string value, bool ok) => AiKeyLimits.HasNoWhitespace(value).ShouldBe(ok);

    [Theory]
    [InlineData("sk-ant-api03_ABC-def.0123456789~", true)]
    [InlineData("schlüssel-0123456789abcdef", false)]
    [InlineData("nul\0inside-0123456789", false)]
    public void Limits_RejectNonAscii(string value, bool ok) => AiKeyLimits.IsPrintableAscii(value).ShouldBe(ok);
}
