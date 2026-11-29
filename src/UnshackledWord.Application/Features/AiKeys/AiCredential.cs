namespace UnshackledWord.Application.Features.AiKeys;

/// <summary>Values of <c>AgentRuns.KeySource</c> (migration 0060).</summary>
public static class AiKeySources
{
    /// <summary>The key of <c>KeyUserId</c> from <c>UserAiKeys</c>.</summary>
    public const string Own = "own";

    /// <summary>The profile's <c>ApiKey</c> from config; Admins without an own key only.</summary>
    public const string Operator = "operator";
}

/// <summary>Values of <c>UserAiKeys.LastFailure</c> (constraint <c>UserAiKeys_LastFailure_CK</c>).</summary>
public static class AiKeyFailures
{
    /// <summary>The provider answered 401/403.</summary>
    public const string Rejected = "rejected";

    /// <summary>Unknown master key id or AES-GCM tag mismatch.</summary>
    public const string Unreadable = "unreadable";

    /// <summary>The profile now points to another kind or host than the key was saved for.</summary>
    public const string HostChanged = "host_changed";
}

/// <summary>
/// The key a run talks to the provider with (roadmap 0032.5). Lives only in the executor's scope and is dropped when the run ends;
/// the plain key is reachable only through <see cref="AiSecret.Use{T}"/> inside the adapters' <c>Authorize</c>.
/// </summary>
public sealed class AiCredential
{
    /// <summary>Keyless local profile: no auth header at all.</summary>
    public static readonly AiCredential None = new(null, null, null, null, null);

    private AiCredential(AiSecret? secret, string? source, int? userId, int? keyId, DateTime? updatedAt)
    {
        Secret = secret;
        Source = source;
        UserId = userId;
        KeyId = keyId;
        UpdatedAt = updatedAt;
    }

    public AiSecret? Secret { get; }

    /// <summary><see cref="AiKeySources.Own"/>, <see cref="AiKeySources.Operator"/> or null (<see cref="None"/>).</summary>
    public string? Source { get; }

    /// <summary>The user whose key (or whose Admin role, for the operator key) the run uses.</summary>
    public int? UserId { get; }

    /// <summary><c>UserAiKeys.Id</c> of an own key.</summary>
    public int? KeyId { get; }

    /// <summary><c>UserAiKeys.UpdatedAt</c> of an own key at resolve time (a newer value means the key was replaced).</summary>
    public DateTime? UpdatedAt { get; }

    public bool IsNone => Secret is null;

    public static AiCredential Own(AiSecret secret, int userId, int keyId, DateTime updatedAt) =>
        new(secret, AiKeySources.Own, userId, keyId, updatedAt);

    public static AiCredential Operator(AiSecret secret, int userId) =>
        new(secret, AiKeySources.Operator, userId, null, null);

    public override string ToString() => $"AiCredential({Source ?? "none"})";
}
