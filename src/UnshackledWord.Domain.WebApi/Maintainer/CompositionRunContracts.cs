namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>
/// Range of a word composition agent run (roadmap 0034.9): the unchecked entries (no check row) of one lexicon language whose priority rank is in the range.
/// The rank is the 1-based position of an entry among all non-proper-name entries of the language in run order (priority, then key), so it does not shift
/// while entries get checked.
/// </summary>
public class CompositionRunRangeRequest
{
    /// <summary><c>greek</c>, <c>hebrew</c> or <c>aramaic</c> (Aramaic and Hebrew share the Hebrew prompt).</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>First rank (1 = first in run order).</summary>
    public int FromRank { get; set; } = 1;

    /// <summary>Last rank; omitted = to the end of the language (the limit, at most 2000, still applies).</summary>
    public int? ToRank { get; set; }

    /// <summary>At most this many entries (1..2000); omitted = up to 2000. The run's rank range ends at the last selected entry.</summary>
    public int? Limit { get; set; }

    /// <summary>Entries per model call (1..200); omitted = 25. Stored on the run, so a resumed run keeps it.</summary>
    public int? BatchSize { get; set; }

    /// <summary>Profile name of <c>AgentMapping:Profiles</c>.</summary>
    public string Profile { get; set; } = string.Empty;

    /// <summary>Model tag; omitted = the profile's model.</summary>
    public string? Model { get; set; }

    /// <summary>Option "Geprüfte erneut prüfen": entries with a check row are asked too (never one with a <c>human</c> set); the answer is only a proposal beside the confirmed set.</summary>
    public bool IncludeChecked { get; set; }
}

public sealed class StartCompositionRunRequest : CompositionRunRangeRequest
{
    public long? MaxTokens { get; set; }
    public decimal? MaxCostUsd { get; set; }
}

public sealed class CompositionRunEstimateResponse
{
    public string Language { get; set; } = string.Empty;
    public string Profile { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string PromptVersion { get; set; } = string.Empty;

    /// <summary>Entries the run would ask (no check row, or with the option a check row that is not <c>human</c>; proper names skipped).</summary>
    public int Entries { get; set; }

    /// <summary>Model calls of the run: <see cref="Entries"/> divided by <see cref="BatchSize"/>, rounded up.</summary>
    public int Batches { get; set; }

    public int BatchSize { get; set; }
    public int FromRank { get; set; }
    public int ToRank { get; set; }
    public long EstimatedInputTokens { get; set; }
    public long EstimatedOutputTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public List<string> Warnings { get; set; } = [];
}

/// <summary>An entry of the run report: <c>rejected</c> (rule broken after the second call) or <c>flagged</c> (unsure, outside the candidates or against a confirmed set; nothing written).</summary>
public sealed class CompositionRunItem
{
    /// <summary>Strong's key, e.g. <c>G0094</c>; the client links it to <c>/bible/strongs/{key}</c>.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>The lexicon word of the entry; empty when the key is no longer in the lexicon.</summary>
    public string Lemma { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    /// <summary>The model's answer as short text, e.g. <c>prefix ἀ- + stem G1342</c>.</summary>
    public string? Answer { get; set; }
}

/// <summary>Run report of a <c>composition</c> run: the entries the maintainer should look at.</summary>
public sealed class CompositionRunReportResponse
{
    public int RunId { get; set; }
    public int Rejected { get; set; }
    public int Flagged { get; set; }
    public List<CompositionRunItem> Items { get; set; } = [];
}
