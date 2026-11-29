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
    public const string FailureRejected = AiKeyFailures.Rejected;
    public const string FailureUnreadable = AiKeyFailures.Unreadable;
    public const string FailureHostChanged = AiKeyFailures.HostChanged;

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

        return await ResolveOwnAsync(owner, profile, retest: false, token);
    }

    public async Task<AiKeyResolution> ResolveForTestAsync(int userId, AgentProfile profile, CancellationToken token = default)
    {
        if (!profile.RequiresApiKey)
        {
            return new AiKeyResolution(AiCredential.None, null);
        }

        var owner = await _repository.GetOwnerAsync(userId, token) ?? new AiKeyOwner(userId, $"Nutzer {userId}", false);
        return await ResolveOwnAsync(owner, profile, retest: true, token);
    }

    public async Task<IReadOnlyDictionary<string, AiAccountModelList>> AccountModelsAsync(int userId, CancellationToken token = default)
    {
        var result = new Dictionary<string, AiAccountModelList>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in await _repository.ListForUserAsync(userId, token))
        {
            if (row.AccountModels is { } tags)
            {
                result[row.Profile] = new AiAccountModelList(tags, row.ModelsCheckedAt);
            }
        }

        return result;
    }

    /// <summary>
    /// Decrypts the own key of <paramref name="owner"/>. <paramref name="retest"/> (the key test) ignores a stored <c>rejected</c> mark,
    /// every other failure state applies as in a run.
    /// </summary>
    private async Task<AiKeyResolution> ResolveOwnAsync(AiKeyOwner owner, AgentProfile profile, bool retest, CancellationToken token)
    {
        var userId = owner.UserId;
        var stored = await _repository.GetSealedAsync(userId, AiKeyService.ProfileKey(profile.Name), token);
        if (stored is null)
        {
            return AiKeyResolution.Missing($"Kein API-Schlüssel von {owner.DisplayName} für Profil {profile.Name}. Unter Konto › KI-Schlüssel hinterlegen und fortsetzen.");
        }

        var record = stored.Record;
        var evaluated = retest && record.LastFailure == AiKeyFailures.Rejected
            ? Evaluate(profile, CloneWithoutFailure(record), owner.IsActiveAdmin, _options)
            : Evaluate(profile, record, owner.IsActiveAdmin, _options);
        switch (evaluated)
        {
            case AiKeyStatus.Rejected:
                return AiKeyResolution.Fail($"Der Anbieter hat den Schlüssel von {owner.DisplayName} für Profil {profile.Name} abgelehnt. Schlüssel ersetzen und fortsetzen.");
            case AiKeyStatus.HostChanged:
                await MarkOnceAsync(record, AiKeyFailures.HostChanged, token);
                return AiKeyResolution.Fail($"Profil {profile.Name} zeigt jetzt auf einen anderen Host; Schlüssel neu eingeben.");
            case AiKeyStatus.StorageDisabled:
                return AiKeyResolution.Fail(AiKeyStatus.StorageDisabled.Reason(profile.Name)!);
            case AiKeyStatus.Unreadable:
                await MarkOnceAsync(record, AiKeyFailures.Unreadable, token);
                return Unreadable();
        }

        try
        {
            var secret = _cipher.Decrypt(stored.Sealed, new AiKeyContext(userId, record.Profile, record.Kind, record.Host));
            return new AiKeyResolution(AiCredential.Own(secret, userId, record.Id, record.UpdatedAt), null);
        }
        catch (AiKeyUnreadableException)
        {
            await MarkOnceAsync(record, AiKeyFailures.Unreadable, token);
            return Unreadable();
        }

        static AiKeyResolution Unreadable() => AiKeyResolution.Fail("Gespeicherter Schlüssel kann nicht gelesen werden (Master-Schlüssel geändert). Bitte neu eingeben.");
    }

    private static AiKeyRecord CloneWithoutFailure(AiKeyRecord r) => new()
    {
        Id = r.Id,
        UserId = r.UserId,
        Profile = r.Profile,
        Kind = r.Kind,
        Host = r.Host,
        MasterKeyId = r.MasterKeyId,
        Last4 = r.Last4,
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt,
        LastUsedAt = r.LastUsedAt,
        AccountModelsJson = r.AccountModelsJson,
        ModelsCheckedAt = r.ModelsCheckedAt,
    };

    public async Task<AiKeyValidity> StillValidAsync(AiCredential credential, AgentProfile profile, CancellationToken token = default)
    {
        if (credential.IsNone || credential.UserId is not { } userId)
        {
            return AiKeyValidity.Valid;
        }

        if (credential.Source == AiKeySources.Operator)
        {
            return (await _repository.GetOwnerAsync(userId, token))?.IsActiveAdmin == true
                ? AiKeyValidity.Valid
                : AiKeyValidity.Invalid("Betreiberschlüssel nur für Admins. Mit eigenem Schlüssel fortsetzen.");
        }

        var updatedAt = credential.KeyId is { } keyId ? await _repository.GetUpdatedAtAsync(keyId, token) : null;
        if (updatedAt is null)
        {
            var name = await NameAsync(userId, token);
            return AiKeyValidity.Invalid($"Schlüssel entfernt: {name} hat keinen API-Schlüssel mehr für Profil {profile.Name}. Unter Konto › KI-Schlüssel hinterlegen und fortsetzen.");
        }

        return updatedAt > credential.UpdatedAt ? AiKeyValidity.Replaced : AiKeyValidity.Valid;
    }

    public async Task<string> RejectedAsync(AiCredential credential, AgentProfile profile, int? statusCode, CancellationToken token = default)
    {
        var http = statusCode is { } code ? $" (HTTP {code})" : string.Empty;
        if (credential.Source == AiKeySources.Operator)
        {
            return $"Betreiberschlüssel für Profil {profile.Name} vom Anbieter abgelehnt{http}. Ein Admin muss ihn in der Konfiguration ersetzen.";
        }

        if (credential is { KeyId: { } keyId, UpdatedAt: { } updatedAt })
        {
            await _repository.MarkFailedAsync(keyId, updatedAt, AiKeyFailures.Rejected, token);
        }

        var name = credential.UserId is { } userId ? await NameAsync(userId, token) : "?";
        return $"API-Schlüssel von {name} für Profil {profile.Name} vom Anbieter abgelehnt{http}. Unter Konto › KI-Schlüssel ersetzen und fortsetzen.";
    }

    public Task MarkUsedAsync(AiCredential credential, CancellationToken token = default) =>
        credential is { Source: AiKeySources.Own, KeyId: { } keyId, UpdatedAt: { } updatedAt }
            ? _repository.MarkUsedAsync(keyId, updatedAt, token)
            : Task.CompletedTask;

    public async Task<string?> DisplayNameAsync(int userId, CancellationToken token = default) =>
        (await _repository.GetOwnerAsync(userId, token))?.DisplayName;

    private async Task<string> NameAsync(int userId, CancellationToken token) =>
        await DisplayNameAsync(userId, token) ?? $"Nutzer {userId}";

    /// <summary>Stores a failure the job found (unknown master key, tag mismatch, other host) so the key page shows it; a row already marked stays as it is.</summary>
    private Task MarkOnceAsync(AiKeyRecord record, string failure, CancellationToken token) =>
        record.LastFailure is null ? _repository.MarkFailedAsync(record.Id, record.UpdatedAt, failure, token) : Task.CompletedTask;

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
