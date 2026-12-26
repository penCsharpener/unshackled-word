namespace UnshackledWord.Domain.WebApi.Speakers;

/// <summary>Selection of a <c>speaker-tag</c> run (roadmap 0041.8b; <c>POST api/maintainer/speakers/ai/runs/estimate</c>).</summary>
public class SpeakerRunRangeRequest
{
    /// <summary><c>gaps</c>, <c>uncertain</c>, <c>range</c> or <c>calibration</c>.</summary>
    public string Selection { get; set; } = string.Empty;

    /// <summary>Omitted = whole Bible; required for <c>range</c>, ignored for <c>calibration</c>.</summary>
    public int? BibleBookId { get; set; }

    /// <summary>Elberfelder counting, only for <c>range</c>.</summary>
    public int? FromChapter { get; set; }

    public int? FromVerse { get; set; }
    public int? ToChapter { get; set; }
    public int? ToVerse { get; set; }

    /// <summary>At most this many passages (1..2000); omitted = all. Ignored for <c>calibration</c>.</summary>
    public int? Limit { get; set; }

    /// <summary>Also ask words with a pending or rejected proposal and words answered unknown.</summary>
    public bool AskAgain { get; set; }

    public string Profile { get; set; } = string.Empty;
    public string? Model { get; set; }
}

/// <summary>Starts a <c>speaker-tag</c> run (<c>POST api/maintainer/speakers/ai/runs</c>).</summary>
public sealed class StartSpeakerRunRequest : SpeakerRunRangeRequest
{
    public long? MaxTokens { get; set; }
    public decimal? MaxCostUsd { get; set; }

    /// <summary>Required for <c>gaps</c> and <c>uncertain</c> without a passed calibration of the model and prompt version.</summary>
    public bool WithoutCalibration { get; set; }
}

public sealed class SpeakerRunEstimateResponse
{
    public string Profile { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string PromptVersion { get; set; } = string.Empty;
    public int Passages { get; set; }
    public int Verses { get; set; }
    public int Words { get; set; }
    public int Requests { get; set; }
    public long EstimatedInputTokens { get; set; }
    public long EstimatedCachedInputTokens { get; set; }
    public long EstimatedOutputTokens { get; set; }

    /// <summary>Omitted when the model has no price (never shown as 0).</summary>
    public decimal? EstimatedCostUsd { get; set; }

    public long? MaxTokens { get; set; }
    public decimal? MaxCostUsd { get; set; }
    public bool ExceedsCap { get; set; }

    /// <summary>The newest completed calibration of the model and prompt version; omitted when there is none.</summary>
    public SpeakerCalibrationResponse? Calibration { get; set; }

    public bool CalibrationNeeded { get; set; }
    public List<string> Warnings { get; set; } = [];
}

public sealed class SpeakerCalibrationResponse
{
    public int RunId { get; set; }
    public string Model { get; set; } = string.Empty;
    public string PromptVersion { get; set; } = string.Empty;

    /// <summary>Omitted while the run has not finished.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    public int Verses { get; set; }
    public int Words { get; set; }
    public int Matching { get; set; }
    public int Wrong { get; set; }
    public int Unknown { get; set; }
    public int Border { get; set; }
    public int Speeches { get; set; }
    public int SpeechesRight { get; set; }

    /// <summary>0..1: matching / (words − unknown).</summary>
    public double Agreement { get; set; }

    /// <summary>0..1: unknown / words.</summary>
    public double UnknownShare { get; set; }

    public bool Passed { get; set; }

    /// <summary>Only in the report of the calibration run.</summary>
    public List<SpeakerCalibrationDifference>? Differences { get; set; }
}

public sealed class SpeakerCalibrationDifference
{
    /// <summary><c>wrong</c>, <c>unknown</c> or <c>border</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }

    /// <summary>Word numbers within the task of the verse.</summary>
    public int From { get; set; }

    public int To { get; set; }

    /// <summary>The original words.</summary>
    public string Words { get; set; } = string.Empty;

    /// <summary>Speaker of the source; omitted for narrator words added at a border.</summary>
    public int? Expected { get; set; }

    /// <summary><c>speaker</c>, <c>narrator</c>, <c>unknown</c> or <c>invalid</c>.</summary>
    public string Answer { get; set; } = string.Empty;

    public int? Answered { get; set; }
    public string? Confidence { get; set; }
    public string? Reason { get; set; }
}

public sealed class SpeakerRunReviewCounts
{
    public int Pending { get; set; }
    public int Accepted { get; set; }
    public int Changed { get; set; }
    public int Rejected { get; set; }
    public int Superseded { get; set; }
}

/// <summary>A speech without proposal (<c>unknown</c>, <c>invalid</c>) or a passage whose call failed (<c>failed</c>).</summary>
public sealed class SpeakerRunReportItem
{
    public string Kind { get; set; } = string.Empty;

    /// <summary>The item; omitted for <c>failed</c>.</summary>
    public int? Id { get; set; }

    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public int Verse { get; set; }

    /// <summary>Last verse of a <c>failed</c> passage.</summary>
    public int? ToVerse { get; set; }

    /// <summary><c>unknown</c>: who it is, when not in the list.</summary>
    public string? Name { get; set; }

    /// <summary>The one speaker whose name or key equals <see cref="Name"/>.</summary>
    public int? SuggestedSpeakerId { get; set; }

    public string? Confidence { get; set; }

    /// <summary>Of the AI; <c>invalid</c>: what was refused; <c>failed</c>: the error of the call.</summary>
    public string? Reason { get; set; }
}

/// <summary><c>GET api/maintainer/speakers/ai/runs/{runId}/report</c>.</summary>
public sealed class SpeakerRunReportResponse
{
    public int RunId { get; set; }
    public string Selection { get; set; } = string.Empty;
    public int? BibleBookId { get; set; }
    public int Passages { get; set; }
    public int Answered { get; set; }
    public int Failed { get; set; }

    /// <summary>Asked words of the answered passages.</summary>
    public int Words { get; set; }

    /// <summary>Speeches stored as pending proposals.</summary>
    public int Proposed { get; set; }

    /// <summary>Speeches answered unknown.</summary>
    public int Unknown { get; set; }

    /// <summary>Speeches without a valid answer.</summary>
    public int Invalid { get; set; }

    /// <summary>Words the answer left as they are.</summary>
    public int Same { get; set; }

    /// <summary>Speeches a person had decided meanwhile.</summary>
    public int Overtaken { get; set; }

    public SpeakerRunReviewCounts Review { get; set; } = new();

    /// <summary>Only for a calibration run.</summary>
    public SpeakerCalibrationResponse? Calibration { get; set; }

    /// <summary>At most 500, in Bible order.</summary>
    public List<SpeakerRunReportItem> Items { get; set; } = [];

    /// <summary>The speakers the items and differences name.</summary>
    public List<SpeakerResponse> Speakers { get; set; } = [];
}

/// <summary><c>GET api/maintainer/speakers/ai/proposals?state=&amp;bibleBookId=&amp;runId=&amp;confidence=&amp;page=&amp;pageSize=</c> (roadmap 0041.8c).</summary>
public sealed class ListSpeakerRunProposalsRequest
{
    /// <summary><c>pending</c>, <c>decided</c> or <c>unknown</c>.</summary>
    public string State { get; set; } = "pending";

    public int? BibleBookId { get; set; }
    public int? RunId { get; set; }

    /// <summary><c>high</c> or <c>low</c>.</summary>
    public string? Confidence { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

/// <summary>One answered speech of an AI run.</summary>
public sealed class SpeakerRunProposalResponse
{
    public int Id { get; set; }

    /// <summary>Omitted for an item without run (seed, deleted run).</summary>
    public int? RunId { get; set; }

    public string? Model { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }

    /// <summary><c>speaker</c>, <c>narrator</c>, <c>unknown</c> or <c>invalid</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>What the AI proposed; only for kind <c>speaker</c>.</summary>
    public int? SpeakerId { get; set; }

    /// <summary><c>unknown</c>: who it is, when not in the list.</summary>
    public string? Name { get; set; }

    /// <summary>The one speaker whose name or key equals <see cref="Name"/>.</summary>
    public int? SuggestedSpeakerId { get; set; }

    public string? Confidence { get; set; }

    /// <summary>Of the AI; <c>invalid</c>: what was refused.</summary>
    public string? Reason { get; set; }

    /// <summary><c>pending</c>, <c>accepted</c>, <c>changed</c>, <c>rejected</c> or <c>superseded</c>; omitted for <c>unknown</c> and <c>invalid</c>.</summary>
    public string? State { get; set; }

    /// <summary>State <c>changed</c>: the maintainer's speaker; omitted = narrator.</summary>
    public int? FinalSpeakerId { get; set; }

    /// <summary>Pending only: the words changed since the answer; only rejecting is possible.</summary>
    public bool Stale { get; set; }

    public List<SpeakerProposalWordResponse> Words { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecidedByDisplayName { get; set; }
}

public sealed class SpeakerRunProposalListResponse
{
    public List<SpeakerRunProposalResponse> Proposals { get; set; } = [];

    /// <summary>Every speaker named above.</summary>
    public List<SpeakerResponse> Speakers { get; set; } = [];

    /// <summary>Items matching the filters.</summary>
    public int Total { get; set; }

    /// <summary>All pending items, whatever the filters.</summary>
    public int Pending { get; set; }

    public int Page { get; set; }
    public int PageSize { get; set; }
}

/// <summary><c>POST api/maintainer/speakers/ai/proposals/decide</c>.</summary>
public sealed class DecideSpeakerRunProposalsRequest
{
    /// <summary>1 to 50, distinct; exactly one for <c>change</c>.</summary>
    public List<int> Ids { get; set; } = [];

    /// <summary><c>accept</c>, <c>change</c> or <c>reject</c>.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary><c>change</c>: this speaker or <see cref="Narrator"/>.</summary>
    public int? SpeakerId { get; set; }

    public bool Narrator { get; set; }
}

public sealed class SpeakerRunDecisionResult
{
    public int Id { get; set; }

    /// <summary><c>ok</c>, <c>stale</c>, <c>notPending</c> or <c>notFound</c>.</summary>
    public string Status { get; set; } = string.Empty;
}

public sealed class DecideSpeakerRunProposalsResponse
{
    /// <summary>In the order of the ids.</summary>
    public List<SpeakerRunDecisionResult> Results { get; set; } = [];

    /// <summary>Pending items after the decisions.</summary>
    public int Pending { get; set; }
}

/// <summary><c>GET api/maintainer/speakers/ai/proposals/{id}/preview?level=</c>; answers <see cref="SpeakerProposalPreviewResponse"/>.</summary>
public sealed class SpeakerRunProposalPreviewRequest
{
    public int Id { get; set; }
    public int Level { get; set; } = 200;
}
