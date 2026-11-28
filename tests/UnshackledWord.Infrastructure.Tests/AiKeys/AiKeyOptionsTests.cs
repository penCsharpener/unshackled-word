using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.Tests.AiKeys;

public class AiKeyOptionsTests
{
    private static string NewKey(int bytes = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    [Fact]
    public void From_WithoutSection_IsDisabled()
    {
        var options = AiKeyOptions.From(Config());

        options.StorageEnabled.ShouldBeFalse();
        options.ActiveKeyId.ShouldBeNull();
    }

    [Fact]
    public void From_WithEmptyComposeDefaults_IsDisabled()
    {
        var options = AiKeyOptions.From(Config(("AiKeys:ActiveKeyId", ""), ("AiKeys:MasterKeys:k1", ""), ("AiKeys:MasterKeysFile", "")));

        options.StorageEnabled.ShouldBeFalse();
    }

    [Fact]
    public void From_WithOneKeyAndNoActiveId_UsesThatKey()
    {
        var options = AiKeyOptions.From(Config(("AiKeys:MasterKeys:k1", NewKey())));

        options.StorageEnabled.ShouldBeTrue();
        options.ActiveKeyId.ShouldBe("k1");
    }

    [Fact]
    public void From_WithShortKey_ThrowsNamingTheIdNotTheValue()
    {
        var value = NewKey(31);

        var e = Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(Config(("AiKeys:MasterKeys:k1", value))));

        e.Message.ShouldContain("'k1'");
        e.Message.ShouldContain("31 bytes");
        e.Message.ShouldNotContain(value);
    }

    [Fact]
    public void From_WithInvalidBase64_Throws()
    {
        Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(Config(("AiKeys:MasterKeys:k1", "not base64 !"))));
    }

    [Fact]
    public void From_WithBadId_ThrowsWithoutEchoingIt()
    {
        var e = Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(Config(("AiKeys:MasterKeys:Key_One", NewKey()))));

        e.Message.ShouldNotContain("Key_One");
    }

    [Fact]
    public void From_WithUnknownActiveId_Throws()
    {
        Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(Config(("AiKeys:ActiveKeyId", "k2"), ("AiKeys:MasterKeys:k1", NewKey()))));
    }

    [Fact]
    public void From_WithTwoKeysAndNoActiveId_Throws()
    {
        Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(Config(("AiKeys:MasterKeys:k1", NewKey()), ("AiKeys:MasterKeys:k2", NewKey()))));
    }

    [Fact]
    public void From_MergesTheFileWithConfiguration()
    {
        var k1 = NewKey();
        var file = $"# rotation\nk1={k1}\n\nk2={NewKey()}\n";

        var options = AiKeyOptions.From(
            Config(("AiKeys:ActiveKeyId", "k2"), ("AiKeys:MasterKeys:k1", k1), ("AiKeys:MasterKeysFile", "/run/secrets/uw")),
            path => path == "/run/secrets/uw" ? file : null);

        options.ActiveKeyId.ShouldBe("k2");
        options.KeyIds.ShouldBe(["k1", "k2"]);
    }

    [Fact]
    public void From_WithSameIdInFileAndConfigButDifferentValues_Throws()
    {
        Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(
            Config(("AiKeys:MasterKeys:k1", NewKey()), ("AiKeys:MasterKeysFile", "/run/secrets/uw")),
            _ => $"k1={NewKey()}"));
    }

    [Fact]
    public void From_WithMissingFile_Throws()
    {
        Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(Config(("AiKeys:MasterKeysFile", "/run/secrets/missing")), _ => null));
    }

    [Fact]
    public void From_WithFileLineWithoutId_ThrowsWithoutEchoingTheLine()
    {
        var value = NewKey();

        var e = Should.Throw<AiKeyConfigurationException>(() => AiKeyOptions.From(Config(("AiKeys:MasterKeysFile", "/f")), _ => value.TrimEnd('=')));

        e.Message.ShouldNotContain(value.TrimEnd('='));
    }
}
