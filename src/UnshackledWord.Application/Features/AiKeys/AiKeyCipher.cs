using System.Security.Cryptography;
using System.Text;

namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>What a stored key is bound to (the AAD): a row copied to another user, profile, kind or host fails to decrypt.</summary>
public sealed record AiKeyContext(int UserId, string Profile, string Kind, string Host)
{
    public byte[] Aad() => Encoding.UTF8.GetBytes($"uw-ai-key:v1|{UserId}|{Profile.ToLowerInvariant()}|{Kind.ToLowerInvariant()}|{Host.ToLowerInvariant()}");
}

/// <summary>An encrypted key as stored in <c>UserAiKeys</c>.</summary>
public sealed record SealedAiKey(string KeyId, byte[] Nonce, byte[] Ciphertext, byte[] Tag);

/// <summary>A stored key cannot be read (unknown master key id, tampered row or wrong binding). Names user and profile only.</summary>
public sealed class AiKeyUnreadableException(int userId, string profile)
    : Exception($"Stored AI key of user {userId} for profile '{profile}' cannot be read.")
{
    public int UserId { get; } = userId;
    public string Profile { get; } = profile;
}

/// <summary>AES-GCM (256-bit master key, 12-byte random nonce per call, 16-byte tag) for personal AI keys (roadmap 0032).</summary>
public sealed class AiKeyCipher
{
    public const int NonceBytes = 12;
    public const int TagBytes = 16;

    private readonly AiKeyOptions _options;

    public AiKeyCipher(AiKeyOptions options)
    {
        _options = options;
    }

    /// <summary>Encrypts with the active master key and a fresh nonce; throws when storage is disabled.</summary>
    public SealedAiKey Encrypt(AiSecret plain, AiKeyContext context)
    {
        var keyId = _options.ActiveKeyId ?? throw new InvalidOperationException("AI key storage is not configured (AiKeys:MasterKeys).");
        var key = _options.MasterKey(keyId)!;
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var tag = new byte[TagBytes];
        var ciphertext = plain.Use(value =>
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            try
            {
                var output = new byte[bytes.Length];
                using var aes = new AesGcm(key, TagBytes);
                aes.Encrypt(nonce, bytes, output, tag, context.Aad());
                return output;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        });
        return new SealedAiKey(keyId, nonce, ciphertext, tag);
    }

    /// <summary>Decrypts a row; any failure (unknown key id, tag mismatch, wrong AAD) is an <see cref="AiKeyUnreadableException"/>.</summary>
    public AiSecret Decrypt(SealedAiKey sealedKey, AiKeyContext context)
    {
        var key = _options.MasterKey(sealedKey.KeyId);
        if (key is null || sealedKey.Nonce.Length != NonceBytes || sealedKey.Tag.Length != TagBytes)
        {
            throw new AiKeyUnreadableException(context.UserId, context.Profile);
        }

        var plain = new byte[sealedKey.Ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(sealedKey.Nonce, sealedKey.Ciphertext, sealedKey.Tag, plain, context.Aad());
            return AiSecret.From(Encoding.UTF8.GetString(plain));
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            throw new AiKeyUnreadableException(context.UserId, context.Profile);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }
}
