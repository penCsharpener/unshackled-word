namespace UnshackledWord.Domain.Models.Dbo.Composition;

/// <summary>
/// One part of a composition set (table <c>StrongsCompositionLinks</c>, migration 0063, roadmap 0034): the word <see cref="ParentKey"/> is formed
/// from <see cref="ComponentKey"/> (or only a <see cref="ComponentForm"/>). Keys, no foreign key to <c>StepStrongsLexicon</c>.
/// </summary>
public sealed class StrongsCompositionLinkDbo
{
    public const string DboName = "\"unshackled-word\".\"StrongsCompositionLinks\"";

    /// <summary>The word that is formed, e.g. <c>G1872</c>.</summary>
    public string ParentKey { get; set; } = default!;

    /// <summary><see cref="StrongsComposition.Proposed"/> or <see cref="StrongsComposition.Confirmed"/>.</summary>
    public string Status { get; set; } = default!;

    /// <summary>1-based, reading order.</summary>
    public short Position { get; set; }

    /// <summary>Null only when the part is a form without an entry.</summary>
    public string? ComponentKey { get; set; }

    /// <summary>ἀ- privative, ἀμφί, Hebrew root letters without a verb.</summary>
    public string? ComponentForm { get; set; }

    /// <summary>One of <see cref="StrongsComposition.Kinds"/>.</summary>
    public string Kind { get; set; } = default!;

    /// <summary>"probably from": shown as "wahrscheinlich".</summary>
    public bool Hedged { get; set; }

    /// <summary>One of <see cref="StrongsComposition.Sources"/>.</summary>
    public string Source { get; set; } = default!;

    public int? AgentRunId { get; set; }
    public int? UserId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
