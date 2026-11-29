namespace UnshackledWord.Domain.WebApi.UserAdmin;

/// <summary>
/// <c>GET api/admin/ai-keys/status</c> (roadmap 0032.9): storage state, rows per master key id and who holds keys.
/// Never a key, never its last four characters, never ciphertext.
/// </summary>
public sealed class AiKeyStorageStatus
{
    /// <summary>False when no master key is configured (<c>AiKeys:MasterKeys</c>).</summary>
    public bool StorageEnabled { get; set; }

    /// <summary>Id used for new and rewrapped rows; null when storage is disabled.</summary>
    public string? ActiveKeyId { get; set; }

    /// <summary>All configured master key ids (sorted).</summary>
    public IReadOnlyList<string> ConfiguredKeyIds { get; set; } = [];

    /// <summary>Stored rows per master key id, including ids that are no longer configured (those rows are unreadable).</summary>
    public IReadOnlyList<AiKeyMasterKeyRows> RowsPerMasterKey { get; set; } = [];

    /// <summary>Rows not on the active key id: what a rewrap would re-encrypt.</summary>
    public int RowsToRewrap { get; set; }

    public IReadOnlyList<AiKeyHolder> Users { get; set; } = [];
}

public sealed class AiKeyMasterKeyRows
{
    public string MasterKeyId { get; set; } = string.Empty;
    public int Rows { get; set; }
    public bool Configured { get; set; }
    public bool Active { get; set; }
}

/// <summary>A user with at least one stored key: name and the profiles only.</summary>
public sealed class AiKeyHolder
{
    public int UserId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public IReadOnlyList<AiKeyHolderProfile> Profiles { get; set; } = [];
}

public sealed class AiKeyHolderProfile
{
    public string Profile { get; set; } = string.Empty;
    public string MasterKeyId { get; set; } = string.Empty;
}

/// <summary><c>POST api/admin/ai-keys/rewrap</c>: counts only.</summary>
public sealed class AiKeyRewrapResponse
{
    public string ActiveKeyId { get; set; } = string.Empty;

    /// <summary>Rows re-encrypted to the active key id.</summary>
    public int Rewrapped { get; set; }

    /// <summary>Rows that could not be decrypted (unknown master key id, tampered row); left untouched.</summary>
    public int Failed { get; set; }

    /// <summary>Rows replaced, removed or rewrapped by someone else between read and write; left as they are.</summary>
    public int Skipped { get; set; }

    /// <summary>Rows still not on the active key id after the run (the failed ones plus any saved meanwhile with an old id).</summary>
    public int Remaining { get; set; }
}
