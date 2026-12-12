namespace UnshackledWord.Domain.WebApi.Admin;

/// <summary>A configured token cap of a profile (<c>AgentMapping:Profiles:&lt;name&gt;:MaxTokensPerRun</c>) or of one of its models.</summary>
public sealed class AgentTokenCapDefault
{
    public string Profile { get; set; } = string.Empty;

    /// <summary>Model tag of a model-level cap; omitted for the profile-level cap.</summary>
    public string? Model { get; set; }

    /// <summary>Omitted when the profile sets no cap.</summary>
    public long? MaxTokensPerRun { get; set; }
}

/// <summary>Admin setting of the token cap of new agent runs (<c>GET/PUT api/admin/settings/agent-token-cap</c>).</summary>
public sealed class AgentTokenCapResponse
{
    /// <summary>The override; omitted when the profile caps apply.</summary>
    public long? Value { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>Highest allowed value.</summary>
    public long Max { get; set; }

    /// <summary>The configured caps that apply without the override.</summary>
    public List<AgentTokenCapDefault> ProfileDefaults { get; set; } = [];
}

public sealed class SetAgentTokenCapRequest
{
    /// <summary>The new cap (1 .. <see cref="AgentTokenCapResponse.Max"/>); null removes the override, so the profile caps apply again.</summary>
    public long? Value { get; set; }
}
