using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.AiKeys;

namespace UnshackledWord.Infrastructure.AiKeys;

/// <summary>
/// <see cref="IAiKeyResolver"/> over <c>UserAiKeys</c> and the profile's operator key (roadmap 0032.5). The rule is in <see cref="Evaluate"/>:
/// an own row always decides (a failed one never falls back), only an active Admin without a row gets the operator key.
/// </summary>
public sealed class AiKeyResolver : IAiKeyResolver
{
    /// <summary><c>UserAiKeys.LastFailure</c> codes.</summary>
    public const string FailureRejected = "rejected";
    public const string FailureUnreadable = "unreadable";
    public const string FailureHostChanged = "host_changed";

    private readonly IAiKeyRepository _repository;
    private readonly AiKeyOptions _options;
    private readonly AiKeyCipher _cipher;

    public AiKeyResolver(IAiKeyRepository repository, AiKeyOptions options, AiKeyCipher cipher)
    {
        _repository = repository;
        _options = options;
        _cipher = cipher;
    }

    public async Task<AiKeyStatus> StatusAsync(int userId, AgentProfile profile, CancellationToken token = default) =>
        (await StatusesAsync(userId, [profile], token))[profile.Name];

    public async Task<IReadOnlyDictionary<string, AiKeyStatus>> StatusesAsync(int userId, IReadOnlyList<AgentProfile> profiles, CancellationToken token = default)
    {
        var result = new Dictionary<string, AiKeyStatus>(StringComparer.OrdinalIgnoreCase);
        if (profiles.All(p => !p.RequiresApiKey))
        {
            foreach (var p in profiles)
            {
                result[p.Name] = AiKeyStatus.NotRequired;
            }

            return result;
        }

        var rows = (await _repository.ListForUserAsync(userId, token)).ToDictionary(r => r.Profile, StringComparer.OrdinalIgnoreCase);
        var owner = await _repository.GetOwnerAsync(userId, token);
        foreach (var p in profiles)
        {
            result[p.Name] = Evaluate(p, rows.GetValueOrDefault(AiKeyService.ProfileKey(p.Name)), owner?.IsActiveAdmin == true, _options);
        }

        return result;
    }

    public async Task<AiKeyResolution> ResolveAsync(int? keyUserId, string? keySource, AgentProfile profile, CancellationToken token = default)
    {
        if (!profile.RequiresApiKey)
        {
            return new AiKeyResolution(AiCredential.None, null);
        }

        if (keyUserId is not { } userId || await _repository.GetOwnerAsync(userId, token) is not { } owner)
        {
            return AiKeyResolution.Fail($"Für diesen Lauf ist kein Schlüsselinhaber festgelegt (Profil {profile.Name}). Fortsetzen verwendet den eigenen Schlüssel.");
        }

        if (keySource == AiKeySources.Operator)
        {
            if (!owner.IsActiveAdmin)
            {
                return AiKeyResolution.Fail("Betreiberschlüssel nur für Admins.");
            }

            return profile.OperatorKey is { } operatorKey
                ? new AiKeyResolution(AiCredential.Operator(operatorKey, userId), null)
                : AiKeyResolution.Fail($"Kein Betreiberschlüssel für Profil {profile.Name} konfiguriert.");
        }

        var stored = await _repository.GetSealedAsync(userId, AiKeyService.ProfileKey(profile.Name), token);
        if (stored is null)
        {
            return AiKeyResolution.Fail($"Kein API-Schlüssel von {owner.DisplayName} für Profil {profile.Name}. Unter Konto › KI-Schlüssel hinterlegen und fortsetzen.");
        }

        switch (Evaluate(profile, stored.Record, owner.IsActiveAdmin, _options))
        {
            case AiKeyStatus.Rejected:
                return AiKeyResolution.Fail($"Der Anbieter hat den Schlüssel von {owner.DisplayName} für Profil {profile.Name} abgelehnt. Schlüssel ersetzen und fortsetzen.");
            case AiKeyStatus.HostChanged:
                return AiKeyResolution.Fail($"Profil {profile.Name} zeigt jetzt auf einen anderen Host; Schlüssel neu eingeben.");
            case AiKeyStatus.StorageDisabled:
                return AiKeyResolution.Fail(AiKeyStatus.StorageDisabled.Reason(profile.Name)!);
            case AiKeyStatus.Unreadable:
                return Unreadable();
        }

        var record = stored.Record;
        try
        {
            var secret = _cipher.Decrypt(stored.Sealed, new AiKeyContext(userId, record.Profile, record.Kind, record.Host));
            return new AiKeyResolution(AiCredential.Own(secret, userId, record.Id, record.UpdatedAt), null);
        }
        catch (AiKeyUnreadableException)
        {
            return Unreadable();
        }

        static AiKeyResolution Unreadable() => AiKeyResolution.Fail("Gespeicherter Schlüssel kann nicht gelesen werden (Master-Schlüssel geändert). Bitte neu eingeben.");
    }

    /// <summary>
    /// The decision without I/O: keyless profile → <c>not_required</c>; an own row decides alone (its failure state, a changed kind or host,
    /// an unknown master key id, disabled storage); no row → <c>operator</c> for an active Admin when the profile has an operator key,
    /// otherwise <c>storage_disabled</c> or <c>missing</c>.
    /// </summary>
    public static AiKeyStatus Evaluate(AgentProfile profile, AiKeyRecord? row, bool isActiveAdmin, AiKeyOptions options)
    {
        if (!profile.RequiresApiKey)
        {
            return AiKeyStatus.NotRequired;
        }

        if (row is not null)
        {
            return row.LastFailure switch
            {
                FailureRejected => AiKeyStatus.Rejected,
                FailureUnreadable => AiKeyStatus.Unreadable,
                FailureHostChanged => AiKeyStatus.HostChanged,
                _ when !string.Equals(row.Kind, profile.Kind, StringComparison.OrdinalIgnoreCase)
                       || !string.Equals(row.Host, AiKeyService.HostOf(profile.BaseUrl), StringComparison.OrdinalIgnoreCase) => AiKeyStatus.HostChanged,
                _ when !options.StorageEnabled => AiKeyStatus.StorageDisabled,
                _ when !options.KeyIds.Contains(row.MasterKeyId, StringComparer.Ordinal) => AiKeyStatus.Unreadable,
                _ => AiKeyStatus.Ok,
            };
        }

        if (isActiveAdmin && profile.HasOperatorKey)
        {
            return AiKeyStatus.Operator;
        }

        return options.StorageEnabled ? AiKeyStatus.Missing : AiKeyStatus.StorageDisabled;
    }
}
