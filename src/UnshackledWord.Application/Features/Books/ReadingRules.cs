namespace UnshackledWord.Application.Features.Books;

/// <summary>The stored values of a reading that decide what may be changed.</summary>
public sealed record ReadingCurrent(PageRange Pages, string State, DateOnly? ClosedOn);

/// <summary>The day a changed reading is closed on, or why the change is refused.</summary>
public sealed record ReadingDecision(ReadingWriteStatus Status, DateOnly? ClosedOn = null);

/// <summary>Page range and state of a reading (roadmap 0047.4). A reading belongs to its reader alone; there is no right for maintainers.</summary>
public static class ReadingRules
{
    /// <summary>The range of a new reading: the book's, narrowed by what is given. Null if it does not lie in the book.</summary>
    public static PageRange? StartRange(PageRange book, int? from, int? to)
    {
        var pages = new PageRange(from ?? book.From, to ?? book.To);

        return pages.From <= pages.To && book.Contains(pages) ? pages : null;
    }

    /// <summary>
    /// The reader may use the book's pages and those of the stored range, which differ once the book is corrected. A range over both is allowed if they
    /// overlap or adjoin, so that no page of neither is taken in.
    /// </summary>
    public static bool MayUse(PageRange wanted, PageRange book, PageRange stored)
    {
        if (wanted.From > wanted.To) return false;
        if (book.Contains(wanted) || stored.Contains(wanted)) return true;

        var connected = book.From <= stored.To + 1 && stored.From <= book.To + 1;

        return connected && new PageRange(Math.Min(book.From, stored.From), Math.Max(book.To, stored.To)).Contains(wanted);
    }

    /// <summary>Pages are recorded only while the reading is open, inside the reader's range and not after <paramref name="today"/>.</summary>
    public static ReadingWriteStatus Entry(ReadingCurrent current, ReadingEntryData entry, DateOnly today)
    {
        if (current.State != ReadingStates.Open) return ReadingWriteStatus.Closed;
        if (entry.ReadOn > today) return ReadingWriteStatus.FutureDate;

        return entry.Pages.From <= entry.Pages.To && current.Pages.Contains(entry.Pages) ? ReadingWriteStatus.Ok : ReadingWriteStatus.OutsideBook;
    }

    /// <summary>
    /// The range changes only while the reading is open. A change to another closed state closes it <paramref name="today"/>, an unchanged state keeps its
    /// day, and an open reading has none.
    /// </summary>
    public static ReadingDecision Change(ReadingCurrent current, PageRange book, ReadingChange change, DateOnly today)
    {
        if (change.Pages != current.Pages)
        {
            if (current.State != ReadingStates.Open) return new ReadingDecision(ReadingWriteStatus.Closed);
            if (!MayUse(change.Pages, book, current.Pages)) return new ReadingDecision(ReadingWriteStatus.OutsideBook);
        }

        DateOnly? closedOn = change.State == ReadingStates.Open ? null
            : change.State == current.State ? current.ClosedOn
            : today;

        return new ReadingDecision(ReadingWriteStatus.Ok, closedOn);
    }
}
