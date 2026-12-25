using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>A recorded paragraph (table <c>PrintLayoutBreaks</c>).</summary>
public sealed record RecordedBreak(int HebRefId, int Position, int EmptyLinesBefore, string QuotedWord);

/// <summary>A recorded page (table <c>PrintLayoutPages</c>).</summary>
public sealed record RecordedPage(int Page, int? LineCount, DateTimeOffset UpdatedAt);

/// <summary>Everything recorded for an edition.</summary>
public sealed record PrintRecorded(IReadOnlyList<RecordedColumn> Columns, IReadOnlyList<RecordedBreak> Breaks, IReadOnlyList<RecordedPage> Pages);

/// <summary>
/// The stored data one page change touches, before or after it; also the JSON of <c>PrintLayoutAudit</c>. <see cref="NextPage"/> is the
/// recorded first column of the next page; <see cref="Breaks"/> are those of the page as it was and as it will be.
/// </summary>
public sealed record PrintPageSnapshot(int? LineCount, IReadOnlyList<RecordedColumn> Columns, RecordedColumn? NextPage, IReadOnlyList<RecordedBreak> Breaks);

/// <summary>Either a refusal or the change.</summary>
/// <param name="HasData">Whether the page still has a row in <c>PrintLayoutPages</c> afterwards.</param>
public sealed record PrintPagePlan(PrintLayoutStatus Status, PrintLayoutProblem? Problem = null, PrintPageSnapshot? Before = null,
    PrintPageSnapshot? After = null, bool HasData = false);

/// <summary>Result of <see cref="PrintPagePlanner.CheckColumns"/>; only <see cref="Problem"/> counts when it is set.</summary>
public sealed record PrintColumnsCheck(PrintLayoutProblem? Problem, SortedDictionary<int, (RecordedColumn Column, int Index)> Columns,
    (RecordedColumn Column, int Index)? Next, List<RecordedColumn> Others, List<(RecordedColumn Column, int Index)> Written);

/// <summary>Values of <c>PrintLayoutAudit.Source</c>.</summary>
public static class PrintLayoutAuditSources
{
    public const string Edit = "edit";
    public const string Proposal = "proposal";
    public const string Import = "import";
}

/// <summary><see cref="Refusal"/> is null if the change was applied or nothing differed.</summary>
public sealed record PrintPageWrite(PrintPagePlan? Refusal = null, bool Changed = false);

public sealed record PrintPageOutcome(PrintLayoutStatus Status, PrintPageResponse? Response = null, PrintLayoutProblem? Problem = null,
    bool Changed = false, PrintPageProposalResponse? Proposal = null);
