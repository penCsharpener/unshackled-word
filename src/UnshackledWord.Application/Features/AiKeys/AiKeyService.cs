using System.Text.Json;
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

    /// <summary><c>AccountModels</c> as JSON text (roadmap 0032.7); null = never tested. Read it through <see cref="AccountModels"/>.</summary>
    public string? AccountModelsJson { get; init; }

    public DateTime? ModelsCheckedAt { get; init; }

    /// <summary>The account's model tags from the last key test or save; null = never tested.</summary>
    public IReadOnlyList<string>? AccountModels => AiAccountModels.FromJson(AccountModelsJson);
}

/// <summary>Table <c>UserAiKeys</c> (migration 0060).</summary>
public interface IAiKeyRepository
{
    /// <summary>The caller's rows, metadata only.</summary>
    Task<IReadOnlyList<AiKeyRecord>> ListForUserAsync(int userId, CancellationToken token = default);

    /// <summary>
    /// Inserts or replaces the caller's key of one profile (new nonce and ciphertext, failure state and cached account
    /// models reset) and appends <c>ai_key_set</c> to the admin log in the same transaction.
    /// </summary>
    Task<AiKeyUpsertResult> UpsertAsync(AiKeyUpsert upsert, CancellationToken token = default);

    /// <summary>Deletes the caller's key of one profile and appends <c>ai_key_removed</c> in the same transaction; false (and no log entry) when there was none.</summary>
    Task<bool> DeleteAsync(int userId, string profile, CancellationToken token = default);

    /// <summary>The sealed key of one profile with its metadata, for the run executor's <see cref="IAiKeyResolver"/> only; null when there is none.</summary>
    Task<StoredAiKey?> GetSealedAsync(int userId, string profile, CancellationToken token = default);

    /// <summary>Display name and Admin state of a key owner (operator fallback, run notes); null for an unknown user.</summary>
    Task<AiKeyOwner?> GetOwnerAsync(int userId, CancellationToken token = default);

    /// <summary><c>UpdatedAt</c> of one row by id (the per-package check of a run, roadmap 0032.6); null when the row is gone.</summary>
    Task<DateTime?> GetUpdatedAtAsync(int keyId, CancellationToken token = default);

    /// <summary>
    /// A successful package: sets <c>LastUsedAt</c> (at most once a minute) and clears the failure state, only while the row is still the
    /// version the run resolved (<paramref name="updatedAt"/>).
    /// </summary>
    Task MarkUsedAsync(int keyId, DateTime updatedAt, CancellationToken token = default);

    /// <summary>Sets <c>LastFailure</c> (<c>rejected</c> | <c>unreadable</c> | <c>host_changed</c>) and <c>LastFailedAt</c>, only while the row is still the version the run resolved.</summary>
    Task MarkFailedAsync(int keyId, DateTime updatedAt, string failure, CancellationToken token = default);

    /// <summary>
    /// A successful key test (roadmap 0032.7): stores the account's model tags (JSON array) and <c>ModelsCheckedAt</c>, and clears a
    /// <c>rejected</c> state (the provider accepted the key again), only while the row is still the version that was tested.
    /// Returns the new <c>ModelsCheckedAt</c>, or null when the row was replaced or removed meanwhile.
    /// </summary>
    Task<DateTime?> SetAccountModelsAsync(int keyId, DateTime updatedAt, string modelsJson, CancellationToken token = default);
}

/// <summary>A row with nonce, ciphertext and tag; only ever handed to <see cref="AiKeyCipher.Decrypt"/>.</summary>
public sealed record StoredAiKey(AiKeyRecord Record, SealedAiKey Sealed);

/// <summary>The user behind <c>AgentRuns.KeyUserId</c>: an active Admin may use the operator key.</summary>
public sealed record AiKeyOwner(int UserId, string DisplayName, bool IsActiveAdmin);

/// <summary>What <see cref="IAiKeyRepository.UpsertAsync"/> stores: the sealed key plus the binding and the last four characters.</summary>
public sealed record AiKeyUpsert(int UserId, string Profile, string Kind, string Host, SealedAiKey Sealed, string Last4);

public sealed record AiKeyUpsertResult(AiKeyRecord Record, bool Replaced);

/// <summary>The details JSON of the admin log entries; profile names and flags only, never the key.</summary>
public static class AiKeyAudit
{
    public static string SetDetails(string profile, bool replaced) =>
        JsonSerializer.Serialize(new { profile, replaced });

    public static string RemoveDetails(string profile) =>
        JsonSerializer.Serialize(new { profile });

    /// <summary>Removal by the system (roadmap 0032.4), e.g. <c>role_revoked</c>.</summary>
    public static string RemoveDetails(string profile, string reason) =>
        JsonSerializer.Serialize(new { profile, reason });

    public const string ReasonRoleRevoked = "role_revoked";
}

public enum AiKeySetStatus
{
    Ok,

    /// <summary>No master key configured (<c>AiKeys:MasterKeys</c>).</summary>
    StorageDisabled,

    UnknownProfile,

    /// <summary>A keyless local profile.</summary>
    KeyNotRequired,
}

public sealed record AiKeySetResult(AiKeySetStatus Status, AiKeyItem? Item = null);

/// <summary>The caller's own keys per configured profile (<c>api/auth/ai-keys</c>).</summary>
public sealed class AiKeyService
{
    private readonly IAiKeyRepository _repository;
    private readonly AiKeyOptions _options;
    private readonly AgentProfiles _profiles;
    private readonly AiKeyCipher _cipher;

    public AiKeyService(IAiKeyRepository repository, AiKeyOptions options, AgentProfiles profiles, AiKeyCipher cipher)
    {
        _repository = repository;
        _options = options;
        _profiles = profiles;
        _cipher = cipher;
    }

    /// <summary>One item per configured profile, joined with the caller's row of that profile (if any).</summary>
    public async Task<ListAiKeysResponse> ListAsync(int userId, CancellationToken token = default)
    {
        var rows = await _repository.ListForUserAsync(userId, token);
        var byProfile = rows.ToDictionary(r => r.Profile, StringComparer.OrdinalIgnoreCase);
        var items = _profiles.Items
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => ToItem(p, byProfile.GetValueOrDefault(p.Name)))
            .ToList();
        return new ListAiKeysResponse { StorageEnabled = _options.StorageEnabled, Items = items };
    }

    /// <summary>
    /// Encrypts and stores the caller's key for a profile (replacing an existing one). The plain key lives only in the
    /// <see cref="AiSecret"/> and the cipher; the admin log gets profile and replaced flag only.
    /// </summary>
    public async Task<AiKeySetResult> SetAsync(int userId, string profile, AiSecret apiKey, CancellationToken token = default)
    {
        var problem = Check(profile, out var configured);

        if (problem is not null)
        {
            return new AiKeySetResult(problem.Value);
        }

        var key = ProfileKey(configured!.Name);
        var host = HostOf(configured.BaseUrl);
        var sealedKey = _cipher.Encrypt(apiKey, new AiKeyContext(userId, key, configured.Kind, host));
        var last4 = apiKey.Use(v => v[^4..]);
        var result = await _repository.UpsertAsync(new AiKeyUpsert(userId, key, configured.Kind, host, sealedKey, last4), token);
        return new AiKeySetResult(AiKeySetStatus.Ok, ToItem(configured, result.Record));
    }

    /// <summary>Removes the caller's key of a profile; false when there was none. Also works for a profile no longer configured.</summary>
    public Task<bool> RemoveAsync(int userId, string profile, CancellationToken token = default) =>
        _repository.DeleteAsync(userId, ProfileKey(profile), token);

    /// <summary>The reason a key cannot be saved for this profile now, or null.</summary>
    public AiKeySetStatus? Check(string profile, out AgentProfile? configured)
    {
        configured = _profiles.Items.FirstOrDefault(p => string.Equals(p.Name, profile.Trim(), StringComparison.OrdinalIgnoreCase));

        if (configured is null)
        {
            return AiKeySetStatus.UnknownProfile;
        }

        if (!configured.RequiresApiKey)
        {
            return AiKeySetStatus.KeyNotRequired;
        }

        return _options.StorageEnabled ? null : AiKeySetStatus.StorageDisabled;
    }

    private AiKeyItem ToItem(AgentProfile p, AiKeyRecord? row) => new()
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
        LastFailure = row is null ? null : FailureOf(p, row),
        LastFailedAt = row?.LastFailedAt,
        ModelsCheckedAt = row?.ModelsCheckedAt,
    };

    /// <summary>
    /// The stored failure, or the one a run would hit now (roadmap 0032.6f): the profile moved to another kind or host
    /// (<c>host_changed</c>), or the row's master key is no longer configured (<c>unreadable</c>).
    /// </summary>
    private string? FailureOf(AgentProfile p, AiKeyRecord row)
    {
        if (row.LastFailure is not null)
        {
            return row.LastFailure;
        }

        if (!string.Equals(row.Kind, p.Kind, StringComparison.OrdinalIgnoreCase) || !string.Equals(row.Host, HostOf(p.BaseUrl), StringComparison.OrdinalIgnoreCase))
        {
            return AiKeyFailures.HostChanged;
        }

        return _options.StorageEnabled && !_options.KeyIds.Contains(row.MasterKeyId, StringComparer.Ordinal) ? AiKeyFailures.Unreadable : null;
    }

    /// <summary>Profile names are stored lower-case (<c>UserAiKeys.Profile</c>, part of the AAD).</summary>
    public static string ProfileKey(string profile) => profile.Trim().ToLowerInvariant();

    /// <summary>The host the key is bound to: only the host, not scheme or port.</summary>
    public static string HostOf(string baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant() : string.Empty;
}

/// <summary>Length and character rules of a personal AI key; shared by the validator.</summary>
public static class AiKeyLimits
{
    public const int MinLength = 16;
    public const int MaxLength = 512;

    public static bool HasNoWhitespace(string? value) => value is null || !value.Any(char.IsWhiteSpace);

    /// <summary>Provider keys are printable ASCII; anything else could not go into an HTTP header (and a header error may echo the value).</summary>
    public static bool IsPrintableAscii(string? value) => value is null || value.All(c => c is >= '!' and <= '~');
}
