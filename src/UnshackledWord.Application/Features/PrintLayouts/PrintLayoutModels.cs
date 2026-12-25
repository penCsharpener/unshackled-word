using UnshackledWord.Domain.Models.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>Who asks; <see cref="UserId"/> is null for an anonymous reader.</summary>
public sealed record PrintLayoutCaller(int? UserId, bool IsMaintainer)
{
    public bool Owns(PrintLayout layout) => UserId is { } id && layout.CreatedByUserId == id;

    /// <summary>Active editions are public; maintainers see all, an author also their own proposed and rejected ones.</summary>
    public bool CanSee(PrintLayout layout) => IsMaintainer || layout.Data.State == PrintLayoutStates.Active || Owns(layout);

    /// <summary>Maintainers, and the author while the edition is proposed.</summary>
    public bool CanChange(PrintLayout layout) => IsMaintainer || (layout.Data.State == PrintLayoutStates.Proposed && Owns(layout));
}

/// <summary>The editable fields of an edition, already validated and normalised (<see cref="Isbns"/> distinct 13 digits, sorted;
/// <see cref="VersePerLineChapters"/> in the form of <see cref="PrintChapterRanges"/>).</summary>
public sealed record PrintLayoutData(
    string Name,
    int FirstPage,
    int LastPage,
    int ColumnsPerPage,
    int LinesPerColumn,
    decimal ColumnWidthEm,
    bool VersePerLine,
    string BookStart,
    bool EvenPagesLeft,
    bool OpenEstimatedPages,
    IReadOnlyList<string> Isbns,
    string State = PrintLayoutStates.Proposed,
    bool ChapterInMargin = false,
    bool IndentParagraphs = false,
    string VersePerLineChapters = "");

/// <summary>One stored edition.</summary>
public sealed record PrintLayout(int Id, PrintLayoutData Data, int? CreatedByUserId, int RecordedPages, DateTimeOffset UpdatedAt,
    string? RejectReason = null);

/// <summary>The edition that already holds an ISBN.</summary>
public sealed record PrintLayoutIsbnConflict(string Isbn13, PrintLayout Other);

public enum PrintLayoutWriteStatus
{
    Ok,
    NotFound,
    Forbidden,
    IsbnInUse,
    RecordedPagesOutside,

    /// <summary>Create only: the caller has <see cref="PrintLayoutRules.MaxProposedLayouts"/> proposed editions.</summary>
    TooManyProposed,
}

/// <param name="PagesOutside">Recorded pages the refused change would leave outside (<see cref="PrintLayoutWriteStatus.RecordedPagesOutside"/>).</param>
public sealed record PrintLayoutWrite(PrintLayoutWriteStatus Status, PrintLayout? Layout = null, PrintLayoutIsbnConflict? Conflict = null,
    int PagesOutside = 0);

/// <summary>
/// Tables <c>PrintLayouts</c> and <c>PrintLayoutIsbns</c> (roadmap 0040.8). Every write of an edition is one transaction that checks <see cref="PrintLayoutCaller.CanChange"/>
/// on the locked row and, for a maintainer, appends the admin log.
/// </summary>
public partial interface IPrintLayoutRepository
{
    /// <summary>The editions the caller may see, by name.</summary>
    Task<IReadOnlyList<PrintLayout>> ListAsync(PrintLayoutCaller caller, CancellationToken token = default);

    /// <summary>Whatever the state; the caller decides visibility.</summary>
    Task<PrintLayout?> GetAsync(int id, CancellationToken token = default);

    /// <summary>The recorded column starts, by page and column.</summary>
    Task<IReadOnlyList<RecordedColumn>> GetColumnsAsync(int id, CancellationToken token = default);

    /// <summary>The recorded paragraphs, in reading order.</summary>
    Task<IReadOnlyList<RecordedBreak>> GetBreaksAsync(int id, CancellationToken token = default);

    /// <summary>The recorded pages, by page.</summary>
    Task<IReadOnlyList<RecordedPage>> GetPagesAsync(int id, CancellationToken token = default);

    /// <summary>
    /// Changes one page in one transaction with the edition locked, so <paramref name="plan"/> sees what it replaces. Writes the audit row
    /// and bumps <c>PrintLayouts.UpdatedAt</c>, unless the plan refuses or changes nothing.
    /// </summary>
    Task<PrintPageWrite> ApplyPageAsync(int id, int page, Func<PrintLayout, PrintRecorded, PrintPagePlan> plan, int userId, string source,
        CancellationToken token = default);

    /// <summary><see cref="PrintLayoutData.State"/> is stored as given; <paramref name="caller"/> must be signed in.</summary>
    Task<PrintLayoutWrite> CreateAsync(PrintLayoutCaller caller, PrintLayoutData data, CancellationToken token = default);

    /// <summary>Replaces fields and ISBNs; the state stays.</summary>
    Task<PrintLayoutWrite> UpdateAsync(int id, PrintLayoutCaller caller, PrintLayoutData data, CancellationToken token = default);

    Task<PrintLayoutWrite> DeleteAsync(int id, PrintLayoutCaller caller, CancellationToken token = default);
}
