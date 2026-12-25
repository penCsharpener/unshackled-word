using UnshackledWord.Application.Features.Notes;
using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>
/// Where every column of a printed edition starts (roadmap 0040.9, docs/roadmaps/0040-book-view/04-print-editions.md, "Unrecorded pages").
/// Pure. A column is numbered by its slot: <c>(page - FirstPage) * ColumnsPerPage + column - 1</c>.
/// <list type="bullet">
/// <item>Recorded columns are the fixed points; Genesis 1:1 at slot 0 and the end of the text after the last slot close both ends. Between two
/// fixed points the characters are divided evenly. (Outside the recorded columns that is what "average, rescaled to the page range" comes to:
/// each end is bounded on both sides.)</item>
/// <item><c>newPage</c>/<c>newLeftPage</c>/<c>newRightPage</c>: a Bible book starting inside such a gap gets the first column of a (left, right)
/// page near its share of the characters. If the gap has too few of those, the one-sided ones fall back to <c>newPage</c>, then the gap is divided as continuous.</item>
/// <item>A recorded column outside the page range or beyond the columns per page is left out and counted as unplaced.</item>
/// <item>A recorded word that is gone is replaced by the nearest real word, one that no longer matches its quoted word is kept; both are
/// marked <c>check</c>.</item>
/// <item>Recorded columns that contradict each other or the page range (not growing, or fewer words than columns between them): the largest
/// consistent set is used; the others are listed as stored, marked <c>check</c>, and ignored by the estimate. Only they can break the
/// otherwise strictly increasing order.</item>
/// <item>A text with fewer words than columns (tests only) gets one column per word.</item>
/// </list>
/// </summary>
public static class PrintColumnEstimator
{
    public sealed record Edition(int FirstPage, int LastPage, int ColumnsPerPage, string BookStart, bool EvenPagesLeft);

    public sealed record Result(IReadOnlyList<PrintColumnResponse> Columns, int Unplaced);

    private readonly record struct Point(int Slot, int Index);

    private readonly record struct Recorded(int Slot, int Index, bool Check);

    public static Result Estimate(PrintBibleText text, Edition edition, IReadOnlyCollection<RecordedColumn> recorded)
    {
        var slots = (int)Math.Min((long)(edition.LastPage - edition.FirstPage + 1) * edition.ColumnsPerPage, text.Count);
        var unplaced = 0;
        var placed = new List<Recorded>(recorded.Count);

        foreach (var column in recorded.OrderBy(c => c.Page).ThenBy(c => c.Column))
        {
            var slot = (long)(column.Page - edition.FirstPage) * edition.ColumnsPerPage + column.Column - 1;
            if (column.Page < edition.FirstPage || column.Column > edition.ColumnsPerPage || slot >= slots)
            {
                unplaced++;
                continue;
            }

            var (index, exact) = text.Find(column.HebRefId, column.Position);
            placed.Add(new Recorded((int)slot, index, !exact || !NoteQuote.Matches(column.QuotedWord, text.Word(index))));
        }

        var anchors = Consistent(placed, text.Count - slots);
        var starts = new int[slots];
        var previous = new Point(0, 0);

        foreach (var anchor in anchors.Select(a => new Point(a.Slot, a.Index)).Append(new Point(slots, text.Count)))
        {
            if (anchor.Slot > previous.Slot)
            {
                FillGap(text, edition, previous, anchor, starts);
            }

            if (anchor.Slot < slots)
            {
                starts[anchor.Slot] = anchor.Index;
            }

            previous = anchor;
        }

        var bySlot = placed.ToDictionary(p => p.Slot);
        var used = anchors.Select(a => a.Slot).ToHashSet();
        var columns = new PrintColumnResponse[slots];
        for (var slot = 0; slot < slots; slot++)
        {
            var isRecorded = bySlot.TryGetValue(slot, out var stored);
            var index = isRecorded ? stored.Index : starts[slot];
            columns[slot] = new PrintColumnResponse
            {
                Page = edition.FirstPage + slot / edition.ColumnsPerPage,
                Column = slot % edition.ColumnsPerPage + 1,
                HebRefId = text.HebRefId(index),
                Position = text.Position(index),
                Estimated = !isRecorded,
                Check = isRecorded && (stored.Check || !used.Contains(slot)) ? true : null,
            };
        }

        return new Result(columns, unplaced);
    }

    /// <summary>
    /// The longest set of recorded columns that leaves a word for every column: with <c>slack = index - slot</c> that means
    /// <c>0 &lt;= slack &lt;= words - columns</c> and a slack that never shrinks (longest non-decreasing subsequence).
    /// </summary>
    private static List<Recorded> Consistent(List<Recorded> placed, int maxSlack)
    {
        var usable = placed.Where(p => p.Index - p.Slot >= 0 && p.Index - p.Slot <= maxSlack).ToList();
        var tails = new List<int>();
        var before = new int[usable.Count];
        for (var i = 0; i < usable.Count; i++)
        {
            var slack = usable[i].Index - usable[i].Slot;
            int low = 0, high = tails.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (usable[tails[middle]].Index - usable[tails[middle]].Slot <= slack) low = middle + 1;
                else high = middle;
            }

            before[i] = low > 0 ? tails[low - 1] : -1;
            if (low == tails.Count) tails.Add(i);
            else tails[low] = i;
        }

        var result = new List<Recorded>(tails.Count);
        for (var i = tails.Count > 0 ? tails[^1] : -1; i >= 0; i = before[i])
        {
            result.Add(usable[i]);
        }

        result.Reverse();

        return result;
    }

    /// <summary>The slots strictly between two fixed points (and slot 0, which is <paramref name="from"/> unless recorded).</summary>
    private static void FillGap(PrintBibleText text, Edition edition, Point from, Point to, int[] starts)
    {
        starts[from.Slot] = from.Index;
        var previous = from;

        foreach (var point in BookPoints(text, edition, from, to).Append(to))
        {
            var characters = text.CharactersBefore(previous.Index);
            var length = (long)text.CharactersBefore(point.Index) - characters;
            var last = previous.Index;
            for (var slot = previous.Slot + 1; slot < point.Slot; slot++)
            {
                var target = characters + length * (slot - previous.Slot) / (point.Slot - previous.Slot);
                last = Math.Clamp(text.NearestWord(target), last + 1, point.Index - (point.Slot - slot));
                starts[slot] = last;
            }

            if (point.Slot < to.Slot)
            {
                starts[point.Slot] = point.Index;
            }

            previous = point;
        }
    }

    private static List<Point> BookPoints(PrintBibleText text, Edition edition, Point from, Point to)
    {
        if (edition.BookStart == PrintLayoutBookStarts.Continuous) return [];

        var books = text.BookStarts.Where(i => i > from.Index && i < to.Index).ToList();
        if (books.Count == 0) return [];

        bool? left = edition.BookStart switch
        {
            PrintLayoutBookStarts.NewLeftPage => true,
            PrintLayoutBookStarts.NewRightPage => false,
            _ => null,
        };

        return (left is not null ? PlaceBooks(text, edition, from, to, books, left) : null)
               ?? PlaceBooks(text, edition, from, to, books, null)
               ?? [];
    }

    /// <summary>Each book start on the allowed column nearest to its share of the gap's characters; null if they do not all fit.</summary>
    /// <param name="left">Only left (true) or right (false) pages; null for both.</param>
    private static List<Point>? PlaceBooks(PrintBibleText text, Edition edition, Point from, Point to, List<int> books, bool? left)
    {
        var allowed = new List<int>();
        for (var slot = from.Slot + 1; slot < to.Slot; slot++)
        {
            var page = edition.FirstPage + slot / edition.ColumnsPerPage;
            if (slot % edition.ColumnsPerPage == 0 && (left is null || (page % 2 == 0 == edition.EvenPagesLeft) == left))
            {
                allowed.Add(slot);
            }
        }

        if (allowed.Count < books.Count) return null;

        var characters = text.CharactersBefore(from.Index);
        var length = (double)text.CharactersBefore(to.Index) - characters;
        var points = new List<Point>(books.Count);
        var next = 0;
        var previous = from;

        for (var book = 0; book < books.Count; book++)
        {
            var target = from.Slot + (to.Slot - from.Slot) * ((text.CharactersBefore(books[book]) - characters) / length);
            // Leave one allowed column for each of the following books.
            var last = allowed.Count - (books.Count - book);
            var at = next;
            while (at < last && Math.Abs(allowed[at + 1] - target) <= Math.Abs(allowed[at] - target)) at++;

            var point = new Point(allowed[at], books[book]);
            if (point.Index - previous.Index < point.Slot - previous.Slot) return null;

            points.Add(point);
            previous = point;
            next = at + 1;
        }

        return to.Index - previous.Index < to.Slot - previous.Slot ? null : points;
    }
}
