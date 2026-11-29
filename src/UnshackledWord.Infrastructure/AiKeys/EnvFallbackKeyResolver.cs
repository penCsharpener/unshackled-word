using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.AiKeys;

/// <summary>
/// Key source of the command line worker (roadmap 0032.8): the stored key of the user wins; only when the user has none
/// (or the key storage is not set up) the plain key from the environment variable is used. The variable is read by the
/// caller (<c>Program</c>), never bound through configuration, so the API cannot pick it up. The key counts as an operator
/// key of that user, valid for the whole process (no database row to check, nothing to mark as used).
/// </summary>
public sealed class EnvFallbackKeyResolver(IAiKeyResolver inner, string? envKey, string envName) : IAiKeyResolver
{
    private readonly AiSecret? _secret = string.IsNullOrEmpty(envKey) ? null : AiSecret.From(envKey);
    private AiCredential? _issued;

    public bool HasEnvKey => _secret is not null;

    /// <summary>The stop message when neither the user's stored key nor the env var exists (names both).</summary>
    public static string NoKeyMessage(string envName, int userId, string profile) =>
        $"No API key for profile {profile}: user {userId} has no stored key (store one under Konto › KI-Schlüssel, the master key must be in the secrets JSON) and the environment variable {envName} is not set.";

    public async Task<AiKeyStatus> StatusAsync(int userId, AgentProfile profile, CancellationToken token = default) =>
        Fallback(await inner.StatusAsync(userId, profile, token));

    public async Task<IReadOnlyDictionary<string, AiKeyStatus>> StatusesAsync(int userId, IReadOnlyList<AgentProfile> profiles, CancellationToken token = default) =>
        (await inner.StatusesAsync(userId, profiles, token)).ToDictionary(p => p.Key, p => Fallback(p.Value));

    public async Task<AiKeyResolution> ResolveAsync(int? keyUserId, string? keySource, AgentProfile profile, CancellationToken token = default)
    {
        if (_secret is not null && keyUserId is { } user && keySource == AiKeySources.Operator
            && await inner.StatusAsync(user, profile, token) is AiKeyStatus.Missing or AiKeyStatus.StorageDisabled)
        {
            _issued = AiCredential.Operator(_secret, user);

            return new AiKeyResolution(_issued, null);
        }

        return await inner.ResolveAsync(keyUserId, keySource, profile, token);
    }

    public Task<AiKeyValidity> StillValidAsync(AiCredential credential, AgentProfile profile, CancellationToken token = default) =>
        IsEnv(credential) ? Task.FromResult(AiKeyValidity.Valid) : inner.StillValidAsync(credential, profile, token);

    public Task<string> RejectedAsync(AiCredential credential, AgentProfile profile, int? statusCode, CancellationToken token = default) =>
        IsEnv(credential)
            ? Task.FromResult($"Provider rejected the API key from {envName} for profile {profile.Name} (HTTP {statusCode}).")
            : inner.RejectedAsync(credential, profile, statusCode, token);

    public Task MarkUsedAsync(AiCredential credential, CancellationToken token = default) =>
        IsEnv(credential) ? Task.CompletedTask : inner.MarkUsedAsync(credential, token);

    public Task<string?> DisplayNameAsync(int userId, CancellationToken token = default) => inner.DisplayNameAsync(userId, token);

    public Task<AiKeyResolution> ResolveForTestAsync(int userId, AgentProfile profile, CancellationToken token = default) =>
        inner.ResolveForTestAsync(userId, profile, token);

    public Task<IReadOnlyDictionary<string, AiAccountModelList>> AccountModelsAsync(int userId, CancellationToken token = default) =>
        inner.AccountModelsAsync(userId, token);

    private bool IsEnv(AiCredential credential) => _issued is not null && ReferenceEquals(credential, _issued);

    private AiKeyStatus Fallback(AiKeyStatus status) =>
        _secret is not null && status is AiKeyStatus.Missing or AiKeyStatus.StorageDisabled ? AiKeyStatus.Operator : status;
}
