namespace UnshackledWord.Domain.WebApi.PrintLayouts;

/// <summary>One page of a printed edition as the editor sees it (roadmap 0040.10, 0040.11).</summary>
public sealed class PrintPageResponse
{
    public int PrintLayoutId { get; init; }
    public int Page { get; init; }

    /// <summary>Send it back unchanged with the next write; omitted if nothing is recorded for the page.</summary>
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>Lines of a page that ends early; omitted for a full page.</summary>
    public int? LineCount { get; init; }

    public IReadOnlyList<PrintPageStartResponse> Columns { get; init; } = [];

    /// <summary>Start of the next page; omitted on the last page.</summary>
    public PrintPageStartResponse? NextPage { get; init; }

    /// <summary>Recorded paragraphs from the first word of this page up to the first word of the next one.</summary>
    public IReadOnlyList<PrintPageBreakResponse> Breaks { get; init; } = [];

    /// <summary>The caller's own pending suggestion for this page (roadmap 0040.12); omitted if there is none.</summary>
    public PrintPagePendingResponse? Pending { get; set; }
}

/// <summary>First word of a column.</summary>
public sealed class PrintPageStartResponse
{
    public int Page { get; init; }
    public int Column { get; init; }
    public int HebRefId { get; init; }
    public int Position { get; init; }

    /// <summary>The word as recorded; for an estimated start the word of our text.</summary>
    public string QuotedWord { get; init; } = string.Empty;

    public bool Estimated { get; init; }

    /// <summary>A recorded value a maintainer should look at; omitted otherwise.</summary>
    public bool? Check { get; init; }
}

public sealed class PrintPageBreakResponse
{
    public int HebRefId { get; init; }
    public int Position { get; init; }
    public int EmptyLinesBefore { get; init; }
    public string QuotedWord { get; init; } = string.Empty;
    public bool? Check { get; init; }
}

/// <summary>
/// What is recorded for one page. It is also what a suggestion stores (roadmap 0040.12). The quoted words are taken from our text by
/// the server.
/// </summary>
public class PrintPageContent
{
    public List<PrintPageColumnRequest?>? Columns { get; set; }
    public List<PrintPageBreakRequest?>? Breaks { get; set; }

    /// <summary>Only for a page that ends early; omitted or null = full.</summary>
    public int? LineCount { get; set; }

    /// <summary>First word of the next page, saved with this page; omitted = leave it as it is.</summary>
    public PrintWordRequest? NextPage { get; set; }
}

/// <summary>Body of <c>PUT api/printLayouts/{id}/pages/{page}</c>.</summary>
public sealed class SavePrintPageRequest : PrintPageContent
{
    public int Id { get; set; }
    public int Page { get; set; }

    /// <summary><c>updatedAt</c> of the page as loaded; omitted if it had none.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class PrintWordRequest
{
    public int HebRefId { get; set; }
    public int Position { get; set; }
}

public sealed class PrintPageColumnRequest
{
    public int Column { get; set; }
    public int HebRefId { get; set; }
    public int Position { get; set; }
}

public sealed class PrintPageBreakRequest
{
    public int HebRefId { get; set; }
    public int Position { get; set; }
    public int EmptyLinesBefore { get; set; }
}

public sealed class PrintPageIdRequest
{
    public int Id { get; set; }
    public int Page { get; set; }
}

/// <summary><c>DELETE api/printLayouts/{id}/pages/{page}?updatedAt=…</c></summary>
public sealed class ClearPrintPageRequest
{
    public int Id { get; set; }
    public int Page { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}
