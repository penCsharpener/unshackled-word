namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>Translate one Strong's entry on demand (roadmap 0036.2; <c>POST api/maintainer/strongs-german/translate</c>).</summary>
public sealed class StrongsGermanTranslateRequest
{
    /// <summary>Strong's number of the page, e.g. <c>H1254</c> or <c>H1254A</c>; the lexicon entry is chosen as on the Strong's page.</summary>
    public string Strongs { get; set; } = string.Empty;

    /// <summary>Kinds to translate: <c>lexicon</c>, <c>derivation</c>, <c>strongsDef</c>. Omitted = all three (<c>kjvDef</c> is never translated).</summary>
    public List<string>? Kinds { get; set; }

    /// <summary>Profile name of <c>AgentMapping:Profiles</c>.</summary>
    public string Profile { get; set; } = string.Empty;

    /// <summary>Model tag; omitted = the profile's model.</summary>
    public string? Model { get; set; }
}

/// <summary>A German row of a key and kind (approved or proposed).</summary>
public sealed class StrongsGermanRowResponse
{
    public string Text { get; set; } = string.Empty;

    /// <summary><c>approved</c> or <c>proposed</c>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary><c>ai</c> or <c>human</c>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>True when the English text changed since the translation (hash differs).</summary>
    public bool Outdated { get; set; }

    public string? Model { get; set; }
}

/// <summary>The German state of one key and kind: the approved text and the open proposal, each or none.</summary>
public sealed class StrongsGermanStateResponse
{
    public string Key { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public StrongsGermanRowResponse? Approved { get; set; }
    public StrongsGermanRowResponse? Proposed { get; set; }
}

/// <summary>Result of one text of a translation: <c>proposed</c> (stored), <c>rejected</c> (validator, not stored) or <c>skipped</c> (no English or too long).</summary>
public sealed class StrongsGermanTranslateItem
{
    public string Key { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;

    /// <summary>The broken rule for <c>rejected</c>, the reason for <c>skipped</c>.</summary>
    public string? Reason { get; set; }

    /// <summary>The state after the call (for <c>proposed</c>), including a former approved text.</summary>
    public StrongsGermanStateResponse? State { get; set; }
}

public sealed class StrongsGermanTranslateResponse
{
    public string Strongs { get; set; } = string.Empty;
    public int RunId { get; set; }
    public string Profile { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string PromptVersion { get; set; } = string.Empty;
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public decimal CostUsd { get; set; }
    public List<StrongsGermanTranslateItem> Items { get; set; } = [];
}

/// <summary>Range of a bulk translation run: entries without any German text, most frequent first (occurrences of the stats snapshot).</summary>
public class StrongsGermanRunRangeRequest
{
    /// <summary>Entry cap of the run, 1..500; omitted = 100.</summary>
    public int? Limit { get; set; }

    /// <summary>Also ask entries whose texts a former run had rejected (the validator).</summary>
    public bool IncludeRejected { get; set; }

    public string Profile { get; set; } = string.Empty;
    public string? Model { get; set; }
}

public sealed class StartStrongsGermanRunRequest : StrongsGermanRunRangeRequest
{
    public long? MaxTokens { get; set; }
    public decimal? MaxCostUsd { get; set; }
}

public sealed class StrongsGermanRunEstimateResponse
{
    public string Profile { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string PromptVersion { get; set; } = string.Empty;

    /// <summary>Entries (model calls) of the run.</summary>
    public int Entries { get; set; }

    /// <summary>Texts of all entries (lexicon texts and dictionary parts).</summary>
    public int Texts { get; set; }

    public long EstimatedInputTokens { get; set; }
    public long EstimatedOutputTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public List<string> Warnings { get; set; } = [];
}

/// <summary>A text the run rejected (rule broken after the second call, or left out by the model).</summary>
public sealed class StrongsGermanRunItem
{
    /// <summary>Lexicon key of the entry that was asked; the client links it to <c>/bible/strongs/{key}</c>.</summary>
    public string Key { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

/// <summary>A proposal the run wrote.</summary>
public sealed class StrongsGermanRunProposal
{
    public string Key { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}

public sealed class StrongsGermanRunReportResponse
{
    public int RunId { get; set; }
    public int Proposed { get; set; }
    public int Rejected { get; set; }
    public List<StrongsGermanRunProposal> Proposals { get; set; } = [];
    public List<StrongsGermanRunItem> Items { get; set; } = [];
}

/// <summary>Approve or reject the proposal of one key and kind.</summary>
public sealed class StrongsGermanTextKeyRequest
{
    public string Key { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
}

/// <summary>A maintainer's own German text for one key and kind (saved as approved, source <c>human</c>).</summary>
public sealed class EditStrongsGermanTextRequest
{
    public string Key { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// Progress of one kind (or the total) of the German Strong's texts (<c>GET api/maintainer/strongs-german/progress</c>). <see cref="Translatable"/>: English text
/// not empty (lexicon per entry key, derivation and strongsDef per dictionary base key that a lexicon entry refers to). <see cref="Approved"/>: an approved row;
/// <see cref="Proposed"/>: only a proposal (AI done, awaiting review); <see cref="Rejected"/>: no row, a former run's validator rejected it;
/// <see cref="Outstanding"/>: the rest.
/// </summary>
public sealed class StrongsGermanProgressCounts
{
    /// <summary><c>lexicon</c>, <c>derivation</c>, <c>strongsDef</c>, or <c>total</c>.</summary>
    public string Kind { get; set; } = string.Empty;
    public int Translatable { get; set; }
    public int Approved { get; set; }
    public int Proposed { get; set; }
    public int Rejected { get; set; }
    public int Outstanding { get; set; }
}

public sealed class StrongsGermanProgressResponse
{
    /// <summary>One entry per translatable kind, in the order lexicon, derivation, strongsDef.</summary>
    public List<StrongsGermanProgressCounts> Kinds { get; set; } = [];
    public StrongsGermanProgressCounts Total { get; set; } = new();
}
