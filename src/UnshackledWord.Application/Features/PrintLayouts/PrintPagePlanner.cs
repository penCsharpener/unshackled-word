using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>
/// The rules of one printed page (roadmap 0040.10, 0040.11). Pure: it validates a wanted state against what is recorded and says what a
/// write changes, so that saving and, later, accepting a suggestion (0040.12) share it.
/// <list type="bullet">
/// <item>Column starts grow with page and column, and leave at least one word for every column in between, also towards the nearest recorded
/// starts before and after and towards both ends of the text.</item>
/// <item>A page runs from the start of its first column to the start of the next page, recorded or estimated (after the change).</item>
/// <item>A save replaces the paragraphs that are on the page both before and after it. A paragraph that a moved page boundary hands to a
/// neighbouring page stays, so that nothing is lost unseen; it is removed there.</item>
/// <item>Clearing removes the columns, the line count and the paragraphs of the page. The start of the next page belongs to that page and
/// stays.</item>
/// </list>
/// </summary>
public static class PrintPagePlanner
{
    /// <summary>The page as the editor sees it.</summary>
    public static PrintPageResponse Describe(PrintBibleText text, PrintLayout layout, PrintRecorded recorded, int page)
    {
        var starts = Estimate(text, layout.Data, recorded.Columns);
        var (from, to) = Range(text, layout.Data, starts, page);
        var stored = recorded.Columns.ToDictionary(c => (c.Page, c.Column));
        var row = recorded.Pages.FirstOrDefault(p => p.Page == page);

        PrintPageStartResponse Start(PrintColumnResponse column) => new()
        {
            Page = column.Page,
            Column = column.Column,
            HebRefId = column.HebRefId,
            Position = column.Position,
            QuotedWord = stored.TryGetValue((column.Page, column.Column), out var c) && !column.Estimated
                ? c.QuotedWord
                : text.Word(text.Find(column.HebRefId, column.Position).Index),
            Estimated = column.Estimated,
            Check = column.Check,
        };

        var breaks = new List<PrintPageBreakResponse>();
        foreach (var item in recorded.Breaks)
        {
            var (index, exact) = text.Find(item.HebRefId, item.Position);
            if (index < from || index >= to) continue;
            // Two stored paragraphs whose words are gone can land on the same word.
            if (breaks.Any(b => b.HebRefId == text.HebRefId(index) && b.Position == text.Position(index))) continue;

            breaks.Add(new PrintPageBreakResponse
            {
                HebRefId = text.HebRefId(index),
                Position = text.Position(index),
                EmptyLinesBefore = item.EmptyLinesBefore,
                QuotedWord = item.QuotedWord,
                Check = !exact || !Features.Notes.NoteQuote.Matches(item.QuotedWord, text.Word(index)) ? true : null,
            });
        }

        return new PrintPageResponse
        {
            PrintLayoutId = layout.Id,
            Page = page,
            UpdatedAt = row?.UpdatedAt,
            LineCount = row?.LineCount,
            Columns = starts.Where(c => c.Page == page).Select(Start).ToList(),
            NextPage = starts.FirstOrDefault(c => c.Page == page + 1 && c.Column == 1) is { } next ? Start(next) : null,
            Breaks = breaks,
        };
    }

    public static bool InRange(PrintLayoutData data, int page) => page >= data.FirstPage && page <= data.LastPage;

    public static PrintLayoutProblem PageOutOfRange(PrintLayoutData data, int page) => new()
    {
        Code = PrintLayoutErrorCodes.PageOutOfRange,
        Message = $"Page {page} is not one of the pages {data.FirstPage} to {data.LastPage} of this edition.",
    };

    /// <summary>What is recorded after an accepted <paramref name="plan"/>; used to show a suggestion next to the current page.</summary>
    public static PrintRecorded Apply(PrintRecorded recorded, int page, PrintPagePlan plan)
    {
        var before = plan.Before!;
        var after = plan.After!;
        var nextChanged = before.NextPage != after.NextPage;
        var columns = recorded.Columns
            .Where(c => c.Page != page && !(nextChanged && c.Page == page + 1 && c.Column == 1))
            .Concat(after.Columns);
        if (nextChanged && after.NextPage is { } next) columns = columns.Append(next);

        var removed = before.Breaks.Select(b => (b.HebRefId, b.Position)).ToHashSet();
        var row = recorded.Pages.FirstOrDefault(p => p.Page == page);
        var pages = recorded.Pages.Where(p => p.Page != page);
        if (plan.HasData) pages = pages.Append(new RecordedPage(page, after.LineCount, row?.UpdatedAt ?? default));

        return new PrintRecorded(
            columns.OrderBy(c => c.Page).ThenBy(c => c.Column).ToList(),
            Sorted(recorded.Breaks.Where(b => !removed.Contains((b.HebRefId, b.Position))).Concat(after.Breaks)),
            pages.OrderBy(p => p.Page).ToList());
    }

    /// <summary>
    /// The page changed since a suggestion was made: its time stamp differs, or the suggestion sets the next page's start and that start was
    /// recorded anew. Not a change: a page without data then that now holds only what the suggestion says too, as after accepting the page
    /// before it, which records where this one begins.
    /// </summary>
    public static bool IsStale(PrintPageProposal proposal, PrintRecorded recorded)
    {
        var page = recorded.Pages.FirstOrDefault(p => p.Page == proposal.Page);
        if (page?.UpdatedAt != proposal.BaseUpdatedAt && !(proposal.BaseUpdatedAt is null && IsPartOf(proposal, page!, recorded))) return true;
        if (proposal.Desired.Content.NextPage is null) return false;

        var next = recorded.Columns.FirstOrDefault(c => c.Page == proposal.Page + 1 && c.Column == 1);
        var expected = proposal.Desired.BaseNextPage;

        return next?.HebRefId != expected?.HebRefId || next?.Position != expected?.Position;
    }

    /// <summary>
    /// What is recorded for the page is all in the suggestion too, so applying it replaces nothing: its first column and maybe others, no line
    /// count, and only suggested paragraphs up to the next recorded start.
    /// </summary>
    private static bool IsPartOf(PrintPageProposal proposal, RecordedPage page, PrintRecorded recorded)
    {
        var content = proposal.Desired.Content;
        var columns = recorded.Columns.Where(c => c.Page == proposal.Page).ToList();
        if (page.LineCount is not null || columns.FirstOrDefault(c => c.Column == 1) is not { } first) return false;

        var from = (first.HebRefId, first.Position);
        var to = recorded.Columns.Where(c => c.Page > proposal.Page).Select(c => (c.HebRefId, c.Position)).DefaultIfEmpty((int.MaxValue, 0)).Min();

        return columns.All(c => content.Columns?.Any(d =>
                   d is not null && d.Column == c.Column && d.HebRefId == c.HebRefId && d.Position == c.Position) == true)
               && recorded.Breaks.Where(b => (b.HebRefId, b.Position).CompareTo(from) >= 0 && (b.HebRefId, b.Position).CompareTo(to) < 0)
                   .All(b => content.Breaks?.Any(d => d is not null && d.HebRefId == b.HebRefId && d.Position == b.Position
                                                      && d.EmptyLinesBefore == b.EmptyLinesBefore) == true);
    }

    /// <summary>Validates <paramref name="content"/> as the new state of <paramref name="page"/>.</summary>
    public static PrintPagePlan Save(PrintBibleText text, PrintLayout layout, PrintRecorded recorded, int page, PrintPageContent content)
    {
        var data = layout.Data;
        var check = CheckColumns(text, data, recorded.Columns, page, content.LineCount, content.Columns, content.NextPage);
        if (check.Problem is { } problem) return Invalid(problem);

        var (columns, next, others, written) = (check.Columns, check.Next, check.Others, check.Written);

        var after = others.Concat(written.Select(w => w.Column)).ToList();
        var oldRange = Range(text, data, Estimate(text, data, recorded.Columns), page);
        var newRange = Range(text, data, Estimate(text, data, after), page);

        var breaks = new Dictionary<(int, int), RecordedBreak>();
        foreach (var input in content.Breaks ?? [])
        {
            var (index, refused) = CheckBreak(text, input);
            if (refused is not null) return Invalid(refused);

            if (index < newRange.From || index >= newRange.To)
            {
                return Invalid(PrintLayoutErrorCodes.BreakOutsidePage, "A paragraph does not lie between the first word of this page and of the next one.",
                    input!.HebRefId, input.Position);
            }

            if (!breaks.TryAdd((input!.HebRefId, input.Position), new RecordedBreak(input.HebRefId, input.Position, input.EmptyLinesBefore, text.Word(index))))
            {
                return Invalid(PrintLayoutErrorCodes.BreakDuplicate, "A word starts a paragraph only once.", input.HebRefId, input.Position);
            }
        }

        var before = Snapshot(text, recorded, page, oldRange, newRange);
        var kept = before.Breaks.Where(b =>
        {
            var index = text.Find(b.HebRefId, b.Position).Index;
            var replaced = Contains(oldRange, index) && Contains(newRange, index);
            return !replaced && !breaks.ContainsKey((b.HebRefId, b.Position));
        });
        var changed = new PrintPageSnapshot(
            content.LineCount,
            columns.Values.Select(c => c.Column).ToList(),
            next?.Column ?? before.NextPage,
            Sorted(kept.Concat(breaks.Values)));

        return new PrintPagePlan(PrintLayoutStatus.Ok, Before: before, After: changed,
            HasData: columns.Count > 0 || content.LineCount is not null || breaks.Count > 0);
    }

    /// <summary>
    /// The rules of the line count and the column starts of one page against what is recorded elsewhere. Shared by <see cref="Save"/> and the
    /// seed import (roadmap 0040.14), which has no use for the rest of the plan.
    /// </summary>
    public static PrintColumnsCheck CheckColumns(PrintBibleText text, PrintLayoutData data, IReadOnlyCollection<RecordedColumn> recorded, int page,
        int? lineCount, IReadOnlyList<PrintPageColumnRequest>? inputs, PrintWordRequest? nextPage)
    {
        var columns = new SortedDictionary<int, (RecordedColumn Column, int Index)>();
        (RecordedColumn Column, int Index)? next = null;
        List<RecordedColumn> others = [];
        List<(RecordedColumn Column, int Index)> written = [];

        PrintColumnsCheck Result(PrintLayoutProblem? problem) => new(problem, columns, next, others, written);

        if (!InRange(data, page)) return Result(PageOutOfRange(data, page));

        if (lineCount is { } lines && (lines < 1 || lines > data.LinesPerColumn))
        {
            return Result(Problem(PrintLayoutErrorCodes.LineCount, $"A page of this edition has 1 to {data.LinesPerColumn} lines."));
        }

        foreach (var input in inputs ?? [])
        {
            if (input is null || input.Column < 1 || input.Column > data.ColumnsPerPage || columns.ContainsKey(input.Column))
            {
                return Result(Problem(PrintLayoutErrorCodes.Column, $"The columns of a page are 1 to {data.ColumnsPerPage}, each at most once."));
            }

            if (Word(text, input.HebRefId, input.Position) is not { } index) return Result(NoSuchWord(input.HebRefId, input.Position));

            columns[input.Column] = (new RecordedColumn(page, input.Column, input.HebRefId, input.Position, text.Word(index)), index);
        }

        if (nextPage is { } word)
        {
            if (page == data.LastPage) return Result(PageOutOfRange(data, page + 1));
            if (Word(text, word.HebRefId, word.Position) is not { } index) return Result(NoSuchWord(word.HebRefId, word.Position));

            next = (new RecordedColumn(page + 1, 1, word.HebRefId, word.Position, text.Word(index)), index);
        }

        if (page == data.FirstPage && columns.TryGetValue(1, out var first) && first.Index != 0)
        {
            return Result(Problem(PrintLayoutErrorCodes.FirstColumn, "The first column of the first page starts with the first word of Genesis 1:1."));
        }

        written = columns.Values.ToList();
        if (next is { } n) written.Add(n);

        others = recorded.Where(c => c.Page != page && !(next is not null && c.Page == page + 1 && c.Column == 1)).ToList();

        return Result(CheckOrder(text, data, others, written));
    }

    /// <summary>The word of a paragraph and its number of empty lines; the word index, or why it is refused.</summary>
    public static (int Index, PrintLayoutProblem? Problem) CheckBreak(PrintBibleText text, PrintPageBreakRequest? input)
    {
        if (input is null || Word(text, input.HebRefId, input.Position) is not { } index)
        {
            return (0, NoSuchWord(input?.HebRefId ?? 0, input?.Position ?? 0));
        }

        return input.EmptyLinesBefore < 0 || input.EmptyLinesBefore > PrintLayoutRules.MaxEmptyLines
            ? (index, Problem(PrintLayoutErrorCodes.EmptyLines, $"A paragraph has 0 to {PrintLayoutRules.MaxEmptyLines} empty lines before it.",
                input.HebRefId, input.Position))
            : (index, null);
    }

    /// <summary>Removes everything recorded for <paramref name="page"/>.</summary>
    public static PrintPagePlan Clear(PrintBibleText text, PrintLayout layout, PrintRecorded recorded, int page)
    {
        if (!InRange(layout.Data, page)) return Invalid(PageOutOfRange(layout.Data, page));

        var range = Range(text, layout.Data, Estimate(text, layout.Data, recorded.Columns), page);
        var before = Snapshot(text, recorded, page, range, range);

        return new PrintPagePlan(PrintLayoutStatus.Ok, Before: before, After: new PrintPageSnapshot(null, [], before.NextPage, []));
    }

    private static PrintPageSnapshot Snapshot(PrintBibleText text, PrintRecorded recorded, int page, (int From, int To) oldRange, (int From, int To) newRange) =>
        new(
            recorded.Pages.FirstOrDefault(p => p.Page == page)?.LineCount,
            recorded.Columns.Where(c => c.Page == page).OrderBy(c => c.Column).ToList(),
            recorded.Columns.FirstOrDefault(c => c.Page == page + 1 && c.Column == 1),
            Sorted(recorded.Breaks.Where(b =>
            {
                var index = text.Find(b.HebRefId, b.Position).Index;
                return Contains(oldRange, index) || Contains(newRange, index);
            })));

    private static List<RecordedBreak> Sorted(IEnumerable<RecordedBreak> breaks) => breaks.OrderBy(b => b.HebRefId).ThenBy(b => b.Position).ToList();

    private static bool Contains((int From, int To) range, int index) => index >= range.From && index < range.To;

    private static int? Word(PrintBibleText text, int hebRefId, int position)
    {
        if (text.Count == 0) return null;

        var (index, exact) = text.Find(hebRefId, position);

        return exact && text.HebRefId(index) == hebRefId ? index : null;
    }

    private static IReadOnlyList<PrintColumnResponse> Estimate(PrintBibleText text, PrintLayoutData data, IReadOnlyCollection<RecordedColumn> recorded) =>
        PrintColumnEstimator.Estimate(text,
            new PrintColumnEstimator.Edition(data.FirstPage, data.LastPage, data.ColumnsPerPage, data.BookStart, data.EvenPagesLeft), recorded).Columns;

    /// <summary>Word indexes of the page: from its first word up to, not including, the first word of the next page.</summary>
    private static (int From, int To) Range(PrintBibleText text, PrintLayoutData data, IReadOnlyList<PrintColumnResponse> starts, int page)
    {
        int Index(int slot) => slot < starts.Count ? text.Find(starts[slot].HebRefId, starts[slot].Position).Index : text.Count;

        var slot = (page - data.FirstPage) * data.ColumnsPerPage;

        return (Index(slot), Index(slot + data.ColumnsPerPage));
    }

    /// <summary>Each written start against the nearest start before and after it, recorded or written.</summary>
    private static PrintLayoutProblem? CheckOrder(PrintBibleText text, PrintLayoutData data, List<RecordedColumn> others,
        List<(RecordedColumn Column, int Index)> written)
    {
        long Slot(RecordedColumn c) => (long)(c.Page - data.FirstPage) * data.ColumnsPerPage + c.Column - 1;

        var slots = (long)(data.LastPage - data.FirstPage + 1) * data.ColumnsPerPage;
        slots = Math.Min(slots, text.Count);

        // Recorded columns without a place in the edition do not count, as in the estimate.
        var all = others
            .Where(c => c.Page >= data.FirstPage && c.Column <= data.ColumnsPerPage && Slot(c) < slots)
            .Select(c => (Column: c, text.Find(c.HebRefId, c.Position).Index))
            .Concat(written)
            .OrderBy(c => Slot(c.Column))
            .ToList();

        foreach (var (column, index) in written)
        {
            var slot = Slot(column);
            var at = all.FindIndex(c => Slot(c.Column) == slot);
            var previous = at > 0 ? all[at - 1] : ((RecordedColumn Column, int Index)?)null;
            var following = at + 1 < all.Count ? all[at + 1] : ((RecordedColumn Column, int Index)?)null;
            // The same word twice would break the unique constraint even where the neighbours look fine.
            var same = all.Where(c => c.Index == index && Slot(c.Column) != slot).Select(c => c.Column).FirstOrDefault();

            RecordedColumn? other = null;
            var fits = slot < slots;
            if (index - (previous?.Index ?? 0) < slot - (previous is { } p ? Slot(p.Column) : 0))
            {
                (fits, other) = (false, previous?.Column);
            }
            else if ((following?.Index ?? text.Count) - index < (following is { } f ? Slot(f.Column) : slots) - slot)
            {
                (fits, other) = (false, following?.Column);
            }
            else if (same is not null)
            {
                (fits, other) = (false, same);
            }

            if (fits) continue;

            return new PrintLayoutProblem
            {
                Code = PrintLayoutErrorCodes.ColumnOrder,
                Message = other is null
                    ? $"Page {column.Page}, column {column.Column} leaves too little text for the columns before or after it."
                    : $"Page {column.Page}, column {column.Column} does not fit page {other.Page}, column {other.Column}: column starts must grow, "
                      + "with text left for every column in between.",
                HebRefId = column.HebRefId,
                Position = column.Position,
                Page = column.Page,
                Column = column.Column,
                OtherPage = other?.Page,
                OtherColumn = other?.Column,
            };
        }

        return null;
    }

    private static PrintPagePlan Invalid(PrintLayoutProblem problem) => new(PrintLayoutStatus.Invalid, problem);

    private static PrintPagePlan Invalid(string code, string message, int? hebRefId = null, int? position = null) =>
        Invalid(Problem(code, message, hebRefId, position));

    private static PrintLayoutProblem Problem(string code, string message, int? hebRefId = null, int? position = null) =>
        new() { Code = code, Message = message, HebRefId = hebRefId, Position = position };

    private static PrintLayoutProblem NoSuchWord(int hebRefId, int position) =>
        Problem(PrintLayoutErrorCodes.UnknownWord, $"There is no word {position} in verse {hebRefId}.", hebRefId, position);
}
