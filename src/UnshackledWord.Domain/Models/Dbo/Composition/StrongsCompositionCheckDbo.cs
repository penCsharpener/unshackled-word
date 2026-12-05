namespace UnshackledWord.Domain.Models.Dbo.Composition;

/// <summary>
/// The composition verdict of one Strong's key and status (table <c>StrongsCompositionChecks</c>, migration 0063, roadmap 0034). A key has at most
/// one confirmed and one proposed row; no confirmed row means unchecked. <see cref="StrongsComposition.Links"/> iff links with the same status exist.
/// </summary>
public sealed class StrongsCompositionCheckDbo
{
    public const string DboName = "\"unshackled-word\".\"StrongsCompositionChecks\"";

    public string Key { get; set; } = default!;

    /// <summary><see cref="StrongsComposition.Proposed"/> or <see cref="StrongsComposition.Confirmed"/>.</summary>
    public string Status { get; set; } = default!;

    /// <summary>One of <see cref="StrongsComposition.Outcomes"/>.</summary>
    public string Outcome { get; set; } = default!;

    /// <summary>One of <see cref="StrongsComposition.Sources"/>.</summary>
    public string Source { get; set; } = default!;

    public int? AgentRunId { get; set; }
    public int? UserId { get; set; }

    /// <summary>AI reason or maintainer note; never exported.</summary>
    public string? Note { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
