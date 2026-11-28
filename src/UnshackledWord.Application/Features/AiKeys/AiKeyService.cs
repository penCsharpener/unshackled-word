using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Domain.WebApi.Auth;

namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>Metadata of one stored key (table <c>UserAiKeys</c>); never nonce, ciphertext or tag.</summary>
public sealed class AiKeyRecord
{
    public int Id { get; init; }
    public int UserId { get; init; }
    public string Profile { get; init; } = string.Empty;
    public string Kind { get; init; } = string.Empty;
    public string Host { get; init; } = string.Empty;
    public string MasterKeyId { get; init; } = string.Empty;
    public string Last4 { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
    public DateTime? LastUsedAt { get; init; }
    public DateTime? LastFailedAt { get; init; }
    public string? LastFailure { get; init; }
}

/// <summary>Table <c>UserAiKeys</c> (migration 0060).</summary>
public interface IAiKeyRepository
{
    /// <summary>The caller's rows, metadata only.</summary>
    Task<IReadOnlyList<AiKeyRecord>> ListForUserAsync(int userId, CancellationToken token = default);
}

/// <summary>The caller's own keys per configured profile (<c>api/auth/ai-keys</c>).</summary>
public sealed class AiKeyService
{
    private readonly IAiKeyRepository _repository;
    private readonly AiKeyOptions _options;
    private readonly AgentProfiles _profiles;

    public AiKeyService(IAiKeyRepository repository, AiKeyOptions options, AgentProfiles profiles)
    {
        _repository = repository;
        _options = options;
        _profiles = profiles;
    }

    /// <summary>One item per configured profile, joined with the caller's row of that profile (if any).</summary>
    public async Task<ListAiKeysResponse> ListAsync(int userId, CancellationToken token = default)
    {
        var rows = await _repository.ListForUserAsync(userId, token);
        var byProfile = rows.ToDictionary(r => r.Profile, StringComparer.OrdinalIgnoreCase);
        var items = _profiles.Items
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p =>
            {
                var row = byProfile.GetValueOrDefault(p.Name);
                return new AiKeyItem
                {
                    Profile = ProfileKey(p.Name),
                    Kind = p.Kind,
                    Host = HostOf(p.BaseUrl),
                    KeyRequired = p.RequiresApiKey,
                    HasKey = row is not null,
                    Last4 = row?.Last4,
                    CreatedAt = row?.CreatedAt,
                    UpdatedAt = row?.UpdatedAt,
                    LastUsedAt = row?.LastUsedAt,
                    LastFailure = row?.LastFailure,
                    LastFailedAt = row?.LastFailedAt,
                };
            })
            .ToList();
        return new ListAiKeysResponse { StorageEnabled = _options.StorageEnabled, Items = items };
    }

    /// <summary>Profile names are stored lower-case (<c>UserAiKeys.Profile</c>, part of the AAD).</summary>
    public static string ProfileKey(string profile) => profile.Trim().ToLowerInvariant();

    /// <summary>The host the key is bound to: only the host, not scheme or port.</summary>
    public static string HostOf(string baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant() : string.Empty;
}
