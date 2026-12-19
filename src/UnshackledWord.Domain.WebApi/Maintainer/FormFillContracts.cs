namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>Selection of a <c>form-fill</c> run (roadmap 0037.11; <c>POST api/maintainer/grammar-forms/additions/runs/estimate</c>).</summary>
public class FormFillRunRangeRequest
{
    /// <summary><c>grc</c>, <c>hbo</c> or <c>arc</c>.</summary>
    public string Language { get; set; } = "grc";

    /// <summary>Part of speech of the lemma groups (<c>verb</c> …); empty = all.</summary>
    public string? PartOfSpeech { get; set; }

    /// <summary>Table id or prefix ending in <c>.*</c> (<c>finite.indicative.*</c>, <c>participle.*</c>); empty = every table.</summary>
    public string? TableFilter { get; set; }

    /// <summary>Lemma groups to ask, most frequent first (1..500, default 20).</summary>
    public int? Limit { get; set; }

    /// <summary>
    /// Re-ask: also fill slots whose addition a maintainer had rejected and slots an earlier run answered "no such form" (null); both are skipped by default. A
    /// proposed or confirmed addition always blocks its slot.
    /// </summary>
    public bool IncludeRejected { get; set; }

    public string Profile { get; set; } = string.Empty;
    public string? Model { get; set; }
}

/// <summary>Starts a <c>form-fill</c> run (<c>POST api/maintainer/grammar-forms/additions/runs</c>).</summary>
public sealed class StartFormFillRunRequest : FormFillRunRangeRequest
{
    public long? MaxTokens { get; set; }
    public decimal? MaxCostUsd { get; set; }
}

public sealed class FormFillRunEstimateResponse
{
    public string Profile { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string PromptVersion { get; set; } = string.Empty;

    /// <summary>Lemma groups (one call each).</summary>
    public int Groups { get; set; }

    /// <summary>Empty slots in those groups.</summary>
    public int Slots { get; set; }

    public long EstimatedInputTokens { get; set; }
    public long EstimatedOutputTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public List<string> Warnings { get; set; } = [];
}

/// <summary>A form a run proposed (the addition with its current review status).</summary>
public sealed class FormFillRunProposal
{
    public int AdditionId { get; set; }
    public string LemmaKey { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Form { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    /// <summary><c>ai</c> while unchanged, <c>human</c> once a maintainer edited it.</summary>
    public string Origin { get; set; } = string.Empty;
}

/// <summary>A slot without proposal: <c>null</c> (no such form), <c>rejected</c> (validator) or <c>extra</c> (code not asked).</summary>
public sealed class FormFillRunItem
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? Form { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Run report of a <c>form-fill</c> run (<c>GET api/maintainer/grammar-forms/additions/runs/{runId}/report</c>).</summary>
public sealed class FormFillRunReportResponse
{
    public int RunId { get; set; }

    /// <summary>The table filter of the run; null = every table.</summary>
    public string? TableFilter { get; set; }

    public int Proposed { get; set; }
    public int Nulls { get; set; }
    public int Rejected { get; set; }
    public int Extras { get; set; }

    /// <summary>Review outcome of the proposals so far: confirmed unchanged, edited by a maintainer (saved as human), rejected (risk "AI-proposed forms look plausible").</summary>
    public int ReviewConfirmed { get; set; }
    public int ReviewEdited { get; set; }
    public int ReviewRejected { get; set; }

    public List<FormFillRunProposal> Proposals { get; set; } = [];
    public List<FormFillRunItem> Items { get; set; } = [];
}
