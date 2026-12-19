namespace UnshackledWord.Domain.WebApi.Maintainer;

/// <summary>Selection of a <c>form-gloss</c> run (roadmap 0037.7; <c>POST api/maintainer/grammar-forms/glosses/runs/estimate</c>).</summary>
public class FormGlossRunRangeRequest
{
    /// <summary><c>grc</c>, <c>hbo</c> or <c>arc</c>.</summary>
    public string Language { get; set; } = "grc";

    /// <summary>Part of speech of the lemma groups (<c>verb</c>, <c>noun</c> …); empty = all.</summary>
    public string? PartOfSpeech { get; set; }

    /// <summary>Lemma groups to ask, most frequent first (1..500, default 20).</summary>
    public int? Limit { get; set; }

    /// <summary>Also ask codes a former run had rejected.</summary>
    public bool IncludeRejected { get; set; }

    public string Profile { get; set; } = string.Empty;
    public string? Model { get; set; }
}

/// <summary>Starts a <c>form-gloss</c> run (<c>POST api/maintainer/grammar-forms/glosses/runs</c>).</summary>
public sealed class StartFormGlossRunRequest : FormGlossRunRangeRequest
{
    public long? MaxTokens { get; set; }
    public decimal? MaxCostUsd { get; set; }
}

public sealed class FormGlossRunEstimateResponse
{
    public string Profile { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string PromptVersion { get; set; } = string.Empty;

    /// <summary>Lemma groups (one call each).</summary>
    public int Groups { get; set; }

    /// <summary>Codes without gloss in those groups.</summary>
    public int Codes { get; set; }

    public long EstimatedInputTokens { get; set; }
    public long EstimatedOutputTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public List<string> Warnings { get; set; } = [];
}

/// <summary>A gloss a run proposed (still waiting for review).</summary>
public sealed class FormGlossRunProposal
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public string Gloss { get; set; } = string.Empty;
}

/// <summary>An answer the validator rejected: missing, extra or empty gloss, ….</summary>
public sealed class FormGlossRunItem
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

/// <summary>Run report of a <c>form-gloss</c> run (<c>GET api/maintainer/grammar-forms/glosses/runs/{runId}/report</c>).</summary>
public sealed class FormGlossRunReportResponse
{
    public int RunId { get; set; }
    public int Proposed { get; set; }
    public int Rejected { get; set; }
    public List<FormGlossRunProposal> Proposals { get; set; } = [];
    public List<FormGlossRunItem> Items { get; set; } = [];
}
