namespace UnshackledWord.Domain.WebApi.Auth;

/// <summary>One configured agent profile and the caller's stored key for it (roadmap 0032). Never the key, never ciphertext.</summary>
public sealed class AiKeyItem
{
    public string Profile { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;

    /// <summary>False for a keyless local profile (local host, not Anthropic/Gemini).</summary>
    public bool KeyRequired { get; set; }

    public bool HasKey { get; set; }

    /// <summary>Last four characters of the stored key, shown to the owner only.</summary>
    public string? Last4 { get; set; }

    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }

    /// <summary><c>rejected</c> | <c>unreadable</c> | <c>host_changed</c>.</summary>
    public string? LastFailure { get; set; }

    public DateTime? LastFailedAt { get; set; }
}

public sealed class ListAiKeysResponse
{
    /// <summary>False when no master key is configured (<c>AiKeys:MasterKeys</c>): keys cannot be saved.</summary>
    public bool StorageEnabled { get; set; }

    public IReadOnlyList<AiKeyItem> Items { get; set; } = [];
}

/// <summary><c>PUT api/auth/ai-keys/{profile}</c>; <see cref="ApiKey"/> is the only place a key enters the API and is never logged or echoed.</summary>
public sealed class SetAiKeyRequest
{
    public string Profile { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
}

public sealed class DeleteAiKeyRequest
{
    public string Profile { get; set; } = string.Empty;
}
