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

    /// <summary>When the account's model list was last read (key test or save, roadmap 0032.7); null = never.</summary>
    public DateTime? ModelsCheckedAt { get; set; }
}

/// <summary><c>POST api/auth/ai-keys/{profile}/test</c>.</summary>
public sealed class TestAiKeyRequest
{
    public string Profile { get; set; } = string.Empty;
}

/// <summary>
/// Result of the key test (roadmap 0032.7): one model-list call to the provider with the stored key, no tokens spent.
/// <see cref="Status"/> is <c>ok</c> | <c>rejected</c> (HTTP 401/403) | <c>unreachable</c> (network, timeout, other HTTP status, no JSON).
/// </summary>
public sealed class TestAiKeyResponse
{
    public bool Ok { get; set; }
    public string Status { get; set; } = string.Empty;

    /// <summary>Every model tag of the account (empty unless <c>ok</c>).</summary>
    public IReadOnlyList<string> Models { get; set; } = [];

    /// <summary>The curated tags of the profile (default model first), so the UI can say "n of m".</summary>
    public IReadOnlyList<string> ConfiguredTags { get; set; } = [];

    /// <summary>Curated tags the account does not offer (typo in the config or a model the account lacks).</summary>
    public IReadOnlyList<string> MissingConfiguredTags { get; set; } = [];

    /// <summary>The account's further models a run may use (only for profiles with <c>AllowAccountModels</c>).</summary>
    public IReadOnlyList<string> AccountModels { get; set; } = [];

    public DateTime? ModelsCheckedAt { get; set; }

    /// <summary>German detail for <c>rejected</c> / <c>unreachable</c> (redacted, never the key).</summary>
    public string? Message { get; set; }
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
