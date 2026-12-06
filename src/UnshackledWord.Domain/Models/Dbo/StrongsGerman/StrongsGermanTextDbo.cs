namespace UnshackledWord.Domain.Models.Dbo.StrongsGerman;

/// <summary>
/// One German text of a Strong's entry (table <c>StrongsGermanTexts</c>, migration 0064, roadmap 0036): the translation of the STEP lexicon text or of one part of the
/// Open Scriptures dictionary. A key and kind has at most one approved and one proposed row.
/// </summary>
public sealed class StrongsGermanTextDbo
{
    public const string DboName = "\"unshackled-word\".\"StrongsGermanTexts\"";

    /// <summary><see cref="StrongsGermanText.KindLexicon"/>: <c>StepStrongsLexicon.StrongsKey</c> (H1254A); dictionary kinds: <c>StrongsDictionary.Key</c> (H1254).</summary>
    public string Key { get; set; } = default!;

    /// <summary>One of <see cref="StrongsGermanText.Kinds"/>.</summary>
    public string Kind { get; set; } = default!;

    /// <summary><see cref="StrongsGermanText.Proposed"/> or <see cref="StrongsGermanText.Approved"/>.</summary>
    public string Status { get; set; } = default!;

    /// <summary>Plain German text, no markup.</summary>
    public string Text { get; set; } = default!;

    /// <summary><see cref="StrongsGermanText.SourceAi"/> or <see cref="StrongsGermanText.SourceHuman"/>.</summary>
    public string Source { get; set; } = default!;

    /// <summary><see cref="StrongsGermanText.HashSource"/> of the English value the text was translated from; null when unknown.</summary>
    public string? SourceHash { get; set; }

    /// <summary>AI model of the translation; never exported.</summary>
    public string? Model { get; set; }

    public int? AgentRunId { get; set; }
    public int? UserId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
