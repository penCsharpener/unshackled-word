using System.Security.Cryptography;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Application.Tests.Features.AiKeys;

public class AiKeyCipherTests
{
    // Generated per test run; never a real key.
    private static readonly string Plain = "uwtest-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private static readonly AiKeyContext Context = new(7, "ollama", "ollama", "ollama.com");

    private static AiKeyOptions Options(string active = "k1", params string[] ids) =>
        AiKeyOptions.FromKeys(active, (ids.Length == 0 ? [active] : ids).ToDictionary(id => id, _ => RandomNumberGenerator.GetBytes(32)));

    private static string Reveal(AiSecret secret) => secret.Use(v => v);

    [Fact]
    public void Encrypt_ThenDecrypt_RoundTrips_AndUsesTheActiveKeyId()
    {
        var cipher = new AiKeyCipher(Options());

        var sealedKey = cipher.Encrypt(AiSecret.From(Plain), Context);

        sealedKey.KeyId.ShouldBe("k1");
        sealedKey.Nonce.Length.ShouldBe(AiKeyCipher.NonceBytes);
        sealedKey.Tag.Length.ShouldBe(AiKeyCipher.TagBytes);
        System.Text.Encoding.UTF8.GetString(sealedKey.Ciphertext).ShouldNotContain(Plain[^8..]);
        Reveal(cipher.Decrypt(sealedKey, Context)).ShouldBe(Plain);
    }

    [Fact]
    public void Decrypt_AfterRotation_ReadsRowsOfTheOldKeyId()
    {
        var keys = new Dictionary<string, byte[]> { ["k1"] = RandomNumberGenerator.GetBytes(32), ["k2"] = RandomNumberGenerator.GetBytes(32) };
        var old = new AiKeyCipher(AiKeyOptions.FromKeys("k1", keys)).Encrypt(AiSecret.From(Plain), Context);

        var rotated = new AiKeyCipher(AiKeyOptions.FromKeys("k2", keys));

        Reveal(rotated.Decrypt(old, Context)).ShouldBe(Plain);
        rotated.Encrypt(AiSecret.From(Plain), Context).KeyId.ShouldBe("k2");
    }

    [Fact]
    public void Decrypt_WithTamperedTag_Throws()
    {
        var cipher = new AiKeyCipher(Options());
        var sealedKey = cipher.Encrypt(AiSecret.From(Plain), Context);
        var tag = sealedKey.Tag.ToArray();
        tag[0] ^= 0x01;

        Should.Throw<AiKeyUnreadableException>(() => cipher.Decrypt(sealedKey with { Tag = tag }, Context));
    }

    [Fact]
    public void Decrypt_WithTamperedCiphertext_Throws()
    {
        var cipher = new AiKeyCipher(Options());
        var sealedKey = cipher.Encrypt(AiSecret.From(Plain), Context);
        var ciphertext = sealedKey.Ciphertext.ToArray();
        ciphertext[^1] ^= 0x80;

        Should.Throw<AiKeyUnreadableException>(() => cipher.Decrypt(sealedKey with { Ciphertext = ciphertext }, Context));
    }

    [Theory]
    [InlineData(8, "ollama", "ollama", "ollama.com")]
    [InlineData(7, "anthropic", "ollama", "ollama.com")]
    [InlineData(7, "ollama", "openai", "ollama.com")]
    [InlineData(7, "ollama", "ollama", "evil.example")]
    public void Decrypt_WithOtherUserProfileKindOrHost_Throws(int userId, string profile, string kind, string host)
    {
        var cipher = new AiKeyCipher(Options());
        var sealedKey = cipher.Encrypt(AiSecret.From(Plain), Context);

        var e = Should.Throw<AiKeyUnreadableException>(() => cipher.Decrypt(sealedKey, new AiKeyContext(userId, profile, kind, host)));

        e.UserId.ShouldBe(userId);
        e.Profile.ShouldBe(profile);
        e.Message.ShouldNotContain(Plain);
    }

    [Fact]
    public void Decrypt_WithUnknownKeyId_Throws()
    {
        var sealedKey = new AiKeyCipher(Options("k1")).Encrypt(AiSecret.From(Plain), Context);
        var other = new AiKeyCipher(Options("k2"));

        Should.Throw<AiKeyUnreadableException>(() => other.Decrypt(sealedKey, Context));
    }

    [Fact]
    public void Decrypt_WithSameIdButOtherMasterKey_Throws()
    {
        var sealedKey = new AiKeyCipher(Options()).Encrypt(AiSecret.From(Plain), Context);

        Should.Throw<AiKeyUnreadableException>(() => new AiKeyCipher(Options()).Decrypt(sealedKey, Context));
    }

    [Fact]
    public void Encrypt_UsesAFreshNonceEveryTime()
    {
        var cipher = new AiKeyCipher(Options());
        var secret = AiSecret.From(Plain);

        var nonces = Enumerable.Range(0, 10_000).Select(_ => Convert.ToHexString(cipher.Encrypt(secret, Context).Nonce)).ToList();

        nonces.Distinct().Count().ShouldBe(10_000);
    }

    [Fact]
    public void Encrypt_WithStorageDisabled_Throws()
    {
        Should.Throw<InvalidOperationException>(() => new AiKeyCipher(AiKeyOptions.Disabled).Encrypt(AiSecret.From(Plain), Context));
    }

    [Fact]
    public void AiSecret_ToString_NeverShowsTheValue()
    {
        var secret = AiSecret.From(Plain);

        secret.ToString().ShouldBe("AiSecret(***)");
        $"{secret}".ShouldNotContain(Plain[^4..]);
        typeof(AiSecret).GetProperties().ShouldBeEmpty();
    }
}
