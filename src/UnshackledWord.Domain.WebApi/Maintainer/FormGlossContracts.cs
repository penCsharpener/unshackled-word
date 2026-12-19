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

/// <summary>Review list of the glosses (<c>GET api/maintainer/grammar-forms/glosses</c>, roadmap 0037.7f).</summary>
public sealed class ListFormGlossesRequest
{
    /// <summary>Part of the lemma key (Strong's number or lemma), empty = all groups.</summary>
    public string? Lemma { get; set; }

    /// <summary><c>proposed</c> (default), <c>confirmed</c>, <c>rejected</c> or <c>all</c>.</summary>
    public string? Status { get; set; }

    /// <summary>1-based page of 50 rows.</summary>
    public int? Page { get; set; }
}

/// <summary>One gloss of the review list with the decoded label and an example spelling of its code.</summary>
public sealed class FormGlossReviewRow
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Lemma { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;

    /// <summary>Decoded German label of the code (empty when the group is gone).</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Most frequent spelling of the code in the group (empty when the group is gone).</summary>
    public string Example { get; set; } = string.Empty;

    public string Gloss { get; set; } = string.Empty;

    /// <summary><c>proposed</c>, <c>confirmed</c> or <c>rejected</c>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary><c>ai</c> or <c>human</c>.</summary>
    public string Source { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class FormGlossListResponse
{
    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>Rows of the whole filter (all pages).</summary>
    public int Total { get; set; }

    /// <summary>Rows per status for the lemma filter (the status filter is not applied).</summary>
    public int Proposed { get; set; }
    public int Confirmed { get; set; }
    public int Rejected { get; set; }

    public List<FormGlossReviewRow> Rows { get; set; } = [];
}

/// <summary>Review of one gloss (<c>PUT api/maintainer/grammar-forms/glosses</c>).</summary>
public sealed class ReviewFormGlossRequest
{
    public string LemmaKey { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Suffix { get; set; } = string.Empty;

    /// <summary><c>confirm</c>, <c>edit</c> (needs <see cref="Gloss"/>; saved confirmed as human) or <c>reject</c>.</summary>
    public string Action { get; set; } = string.Empty;

    public string? Gloss { get; set; }
}

/// <summary>The gloss after a review.</summary>
public sealed class ReviewFormGlossResponse
{
    public string Gloss { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }
}
