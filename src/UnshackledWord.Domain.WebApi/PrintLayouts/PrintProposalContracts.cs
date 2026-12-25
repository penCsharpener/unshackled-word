namespace UnshackledWord.Domain.WebApi.PrintLayouts;

/// <summary>One page suggestion as its author sees it (roadmap 0040.12).</summary>
public sealed class PrintPageProposalResponse
{
    public int Id { get; init; }
    public int PrintLayoutId { get; init; }
    public string PrintLayoutName { get; init; } = string.Empty;
    public int Page { get; init; }

    /// <summary><c>pending</c>, <c>accepted</c>, <c>rejected</c> or <c>superseded</c>.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>The suggested state of the page, as sent.</summary>
    public PrintPageContent Content { get; init; } = new();

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>When accepted, rejected or superseded; omitted while pending.</summary>
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>The maintainer's reason of a rejection; omitted when none was given.</summary>
    public string? Reason { get; init; }
}

/// <summary>202 answer of <c>PUT api/printLayouts/{id}/pages/{page}</c> for non-maintainers.</summary>
public sealed class PrintPageProposalCreatedResponse
{
    public PrintPageProposalResponse Proposal { get; init; } = new();
}

/// <summary>The caller's own pending suggestion on a page.</summary>
public sealed class PrintPagePendingResponse
{
    public int Id { get; init; }
    public PrintPageContent Content { get; init; } = new();
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>The page changed since the suggestion was made.</summary>
    public bool Stale { get; init; }
}

/// <summary><c>GET api/printLayouts/proposals/mine</c>: the caller's page suggestions, newest first (at most 200), all states.</summary>
public sealed class MyPrintProposalsResponse
{
    public IReadOnlyList<PrintPageProposalResponse> Proposals { get; init; } = [];
}

/// <summary>One pending page suggestion in the review list.</summary>
public sealed class PrintPageReviewItemResponse
{
    public int Id { get; init; }
    public int PrintLayoutId { get; init; }
    public string PrintLayoutName { get; init; } = string.Empty;

    /// <summary><c>proposed</c>: the edition must be accepted before this suggestion can be.</summary>
    public string PrintLayoutState { get; init; } = string.Empty;

    public int Page { get; init; }

    /// <summary>The page as it is now.</summary>
    public PrintPageResponse Current { get; init; } = new();

    /// <summary>The page as it would be after accepting; omitted if the suggestion no longer passes the rules (<see cref="Problem"/>).</summary>
    public PrintPageResponse? Proposed { get; init; }

    public PrintLayoutProblem? Problem { get; init; }

    /// <summary>The suggestion as sent.</summary>
    public PrintPageContent Content { get; init; } = new();

    public int AuthorUserId { get; init; }
    public string AuthorDisplayName { get; init; } = string.Empty;
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary><c>updatedAt</c> of the page the suggestion started from; omitted if nothing was recorded then.</summary>
    public DateTimeOffset? BaseUpdatedAt { get; init; }

    /// <summary>The page changed since then: accepting needs <c>force</c>.</summary>
    public bool Stale { get; init; }
}

/// <summary>One proposed edition in the review list.</summary>
public sealed class PrintEditionReviewItemResponse
{
    public PrintLayoutResponse PrintLayout { get; init; } = new();
    public int? AuthorUserId { get; init; }
    public string? AuthorDisplayName { get; init; }
}

/// <summary><c>GET api/maintainer/print-layout-proposals</c>: proposed editions (all) and one page of the pending page suggestions.</summary>
public sealed class PrintProposalReviewListResponse
{
    public IReadOnlyList<PrintEditionReviewItemResponse> Editions { get; init; } = [];

    /// <summary>By edition, page and creation time.</summary>
    public IReadOnlyList<PrintPageReviewItemResponse> Pages { get; init; } = [];

    /// <summary>Pending page suggestions over all list pages.</summary>
    public int Total { get; init; }

    public int Page { get; init; }
    public int PageSize { get; init; }
}

public sealed class ListPrintProposalsRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

/// <summary><c>POST api/maintainer/print-layout-proposals/{id}/accept</c>; body optional.</summary>
public sealed class AcceptPrintProposalRequest
{
    public int Id { get; set; }

    /// <summary>Apply a stale suggestion anyway (the maintainer saw the current state).</summary>
    public bool Force { get; set; }
}

/// <summary><c>POST …/reject</c> of a page suggestion or a proposed edition; body optional.</summary>
public sealed class RejectPrintProposalRequest
{
    public int Id { get; set; }

    /// <summary>Shown to the author; max 500 characters after trimming, empty = none.</summary>
    public string? Reason { get; set; }
}

public sealed class AcceptPrintProposalResponse
{
    public PrintPageProposalResponse Proposal { get; init; } = new();

    /// <summary>The page after applying.</summary>
    public PrintPageResponse Page { get; init; } = new();
}
