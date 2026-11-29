using UnshackledWord.Application.Features.AgentMapping;

namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>Whether a user can run a profile and with which key (<c>keyStatus</c> of <c>api/maintainer/agent-runs/profiles</c>).</summary>
public enum AiKeyStatus
{
    /// <summary>A readable own key.</summary>
    Ok,

    /// <summary>Active Admin without an own row for the profile, the profile has an operator key.</summary>
    Operator,

    Missing,

    /// <summary>The provider rejected the own key; never falls back to the operator key.</summary>
    Rejected,

    Unreadable,
    HostChanged,
    StorageDisabled,

    /// <summary>Keyless local profile.</summary>
    NotRequired,
}

public static class AiKeyStatuses
{
    public static string Code(this AiKeyStatus status) => status switch
    {
        AiKeyStatus.Ok => "ok",
        AiKeyStatus.Operator => "operator",
        AiKeyStatus.Missing => "missing",
        AiKeyStatus.Rejected => "rejected",
        AiKeyStatus.Unreadable => "unreadable",
        AiKeyStatus.HostChanged => "host_changed",
        AiKeyStatus.StorageDisabled => "storage_disabled",
        _ => "not_required",
    };

    public static bool CanRun(this AiKeyStatus status) => status is AiKeyStatus.Ok or AiKeyStatus.Operator or AiKeyStatus.NotRequired;

    /// <summary><c>AgentRuns.KeySource</c> of a run started with this status; null for a keyless profile.</summary>
    public static string? KeySource(this AiKeyStatus status) => status switch
    {
        AiKeyStatus.Ok => AiKeySources.Own,
        AiKeyStatus.Operator => AiKeySources.Operator,
        _ => null,
    };

    /// <summary>Why the caller cannot run the profile (German UI text), or null when they can.</summary>
    public static string? Reason(this AiKeyStatus status, string profile) => status switch
    {
        AiKeyStatus.Missing => $"Kein eigener Schlüssel für Profil {profile}. Unter Konto › KI-Schlüssel hinterlegen.",
        AiKeyStatus.Rejected => $"Der Anbieter hat den eigenen Schlüssel für Profil {profile} abgelehnt. Unter Konto › KI-Schlüssel ersetzen oder entfernen.",
        AiKeyStatus.Unreadable => $"Der gespeicherte Schlüssel für Profil {profile} ist nicht lesbar (Master-Schlüssel geändert). Bitte neu eingeben.",
        AiKeyStatus.HostChanged => $"Profil {profile} zeigt jetzt auf einen anderen Host. Bitte den Schlüssel neu eingeben.",
        AiKeyStatus.StorageDisabled => "Der Schlüsselspeicher ist nicht eingerichtet (AiKeys:MasterKeys). Ein Admin muss ihn konfigurieren.",
        _ => null,
    };
}

/// <summary>The key decision of a run start or resume: what the request stores in <c>AgentRuns.KeyUserId</c> / <c>KeySource</c>.</summary>
public sealed record AiKeyCheck(AiKeyStatus Status, int? KeyUserId, string? KeySource, string? Error, bool ModelUnavailable = false)
{
    /// <summary>The key allows the run and (roadmap 0032.7) the model is curated or in the own key's account list.</summary>
    public bool CanRun => Status.CanRun() && !ModelUnavailable;

    public static AiKeyCheck For(AiKeyStatus status, int userId, AgentProfile profile) => new(
        status,
        status.KeySource() is null ? null : userId,
        status.KeySource(),
        status.Reason(profile.Name));
}

/// <summary>The credential of a run at job time, or the run note when there is none.</summary>
public sealed record AiKeyResolution(AiCredential? Credential, string? Error, bool NoKey = false)
{
    public static AiKeyResolution Fail(string error) => new(null, error);

    /// <summary>The user has no own row for the profile.</summary>
    public static AiKeyResolution Missing(string error) => new(null, error, NoKey: true);
}

/// <summary>
/// Picks the key of a run (roadmap 0032.5, <c>04-run-key-resolution.md</c>). The request side only checks
/// (<see cref="StatusAsync"/>, never decrypts); the background job decrypts (<see cref="ResolveAsync"/>).
/// An own key always wins; only an active Admin without an own row falls back to the profile's operator key;
/// a row in a failure state never falls back.
/// </summary>
public interface IAiKeyResolver
{
    Task<AiKeyStatus> StatusAsync(int userId, AgentProfile profile, CancellationToken token = default);

    /// <summary>The status of every given profile for one user (one round trip per table, for the profile list).</summary>
    Task<IReadOnlyDictionary<string, AiKeyStatus>> StatusesAsync(int userId, IReadOnlyList<AgentProfile> profiles, CancellationToken token = default);

    /// <summary>
    /// The credential of a run: <see cref="AiCredential.None"/> for a keyless profile, the operator key when
    /// <paramref name="keySource"/> is <c>operator</c> and <paramref name="keyUserId"/> is still an active Admin,
    /// otherwise the decrypted own key of <paramref name="keyUserId"/>.
    /// </summary>
    Task<AiKeyResolution> ResolveAsync(int? keyUserId, string? keySource, AgentProfile profile, CancellationToken token = default);

    /// <summary>
    /// The check before each package (roadmap 0032.6): an own key must still exist (one indexed select on <c>Id</c>, <c>UpdatedAt</c>),
    /// a newer <c>UpdatedAt</c> means it was replaced (the caller re-resolves); the operator key needs the user to still be an active Admin.
    /// </summary>
    Task<AiKeyValidity> StillValidAsync(AiCredential credential, AgentProfile profile, CancellationToken token = default);

    /// <summary>The provider rejected the key (401/403): marks an own row <c>rejected</c> and returns the run note.</summary>
    Task<string> RejectedAsync(AiCredential credential, AgentProfile profile, int? statusCode, CancellationToken token = default);

    /// <summary>A successful package: <c>LastUsedAt</c> of an own row (at most once a minute) and the failure state cleared.</summary>
    Task MarkUsedAsync(AiCredential credential, CancellationToken token = default);

    /// <summary>Display name of a user for run notes ("Resumed by …"); null for an unknown user.</summary>
    Task<string?> DisplayNameAsync(int userId, CancellationToken token = default);

    /// <summary>
    /// The key test (roadmap 0032.7): decrypts the caller's own key like <see cref="ResolveAsync"/> with key source <c>own</c>, but a row
    /// marked <c>rejected</c> is tested again (a successful test clears the mark). Never the operator key.
    /// </summary>
    Task<AiKeyResolution> ResolveForTestAsync(int userId, AgentProfile profile, CancellationToken token = default);

    /// <summary>The account model lists of the user's own keys by profile key (lower-case); profiles never tested are missing.</summary>
    Task<IReadOnlyDictionary<string, AiAccountModelList>> AccountModelsAsync(int userId, CancellationToken token = default);
}

public enum AiKeyValidityKind
{
    Valid,

    /// <summary>The own row has a newer <c>UpdatedAt</c>: resolve again and go on with the new key.</summary>
    Replaced,

    /// <summary>Removed, or the operator key's user is no longer an active Admin: the run stops (<c>failed</c>, resumable).</summary>
    Invalid,
}

/// <summary>Result of <see cref="IAiKeyResolver.StillValidAsync"/>; <see cref="Error"/> is the run note of <see cref="AiKeyValidityKind.Invalid"/>.</summary>
public sealed record AiKeyValidity(AiKeyValidityKind Kind, string? Error = null)
{
    public static readonly AiKeyValidity Valid = new(AiKeyValidityKind.Valid);
    public static readonly AiKeyValidity Replaced = new(AiKeyValidityKind.Replaced);

    public static AiKeyValidity Invalid(string error) => new(AiKeyValidityKind.Invalid, error);
}

/// <summary>Start and resume share this: check the caller, then the run stores <see cref="AiKeyCheck.KeyUserId"/> and <see cref="AiKeyCheck.KeySource"/>.</summary>
public static class AiKeyResolverExtensions
{
    public static async Task<AiKeyCheck> CheckAsync(this IAiKeyResolver resolver, int userId, AgentProfile profile, CancellationToken token = default) =>
        AiKeyCheck.For(await resolver.StatusAsync(userId, profile, token), userId, profile);

    /// <summary>
    /// <see cref="CheckAsync(IAiKeyResolver, int, AgentProfile, CancellationToken)"/> plus the model rule of roadmap 0032.7: the model must be curated,
    /// or (profile with <c>AllowAccountModels</c>, own key only) be in that key's account list; otherwise the check fails with
    /// "Modell … nicht verfügbar für diesen Schlüssel".
    /// </summary>
    public static async Task<AiKeyCheck> CheckAsync(this IAiKeyResolver resolver, int userId, AgentProfile profile, string model, CancellationToken token = default)
    {
        var check = await resolver.CheckAsync(userId, profile, token);
        if (!check.CanRun || profile.IsCurated(model))
        {
            return check;
        }

        IReadOnlyList<string>? account = null;
        if (profile.AllowAccountModels && check.KeySource == AiKeySources.Own
            && (await resolver.AccountModelsAsync(userId, token)).TryGetValue(AiKeyService.ProfileKey(profile.Name), out var list))
        {
            account = list.Tags;
        }

        return AiAccountModels.IsAvailable(profile, model, check.KeySource, account)
            ? check
            : check with { Error = AiAccountModels.Unavailable(profile, model, check.KeySource), ModelUnavailable = true };
    }
}
