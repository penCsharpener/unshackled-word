namespace UnshackledWord.Domain.WebApi.PrintLayouts;

/// <summary>One printed edition (roadmap 0040.8).</summary>
public sealed class PrintLayoutResponse
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;

    /// <summary>Page of Genesis 1:1.</summary>
    public int FirstPage { get; init; }

    /// <summary>Page of Revelation 22:21.</summary>
    public int LastPage { get; init; }

    public int ColumnsPerPage { get; init; }
    public int LinesPerColumn { get; init; }
    public decimal ColumnWidthEm { get; init; }
    public bool VersePerLine { get; init; }

    /// <summary><c>continuous</c>, <c>newPage</c> (left or right), <c>newLeftPage</c> or <c>newRightPage</c>.</summary>
    public string BookStart { get; init; } = string.Empty;

    public bool EvenPagesLeft { get; init; }
    public bool OpenEstimatedPages { get; init; }

    /// <summary>Chapter numbers stand in the margin like verse numbers, not over two lines of the text.</summary>
    public bool ChapterInMargin { get; init; }

    /// <summary>The first line of a recorded paragraph is indented.</summary>
    public bool IndentParagraphs { get; init; }

    /// <summary>
    /// Chapters in which every verse starts a new line, whatever <see cref="VersePerLine"/> says: ranges of <c>book * 1000 + chapter</c>
    /// separated by spaces, e.g. <c>19001-19150 20010-20029</c>; empty for none.
    /// </summary>
    public string VersePerLineChapters { get; init; } = string.Empty;

    /// <summary><c>proposed</c>, <c>active</c> or <c>rejected</c>.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>13 digits each, sorted.</summary>
    public IReadOnlyList<string> Isbns { get; init; } = [];

    public int RecordedPages { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>True if the signed-in caller created the edition; omitted otherwise.</summary>
    public bool? Own { get; init; }

    /// <summary>Why a maintainer rejected the edition; only for <c>rejected</c> ones with a reason.</summary>
    public string? Reason { get; init; }
}

public sealed class ListPrintLayoutsResponse
{
    public IReadOnlyList<PrintLayoutResponse> PrintLayouts { get; init; } = [];
}

/// <summary>Body of <c>POST api/printLayouts</c>; the whole edition, ISBNs included.</summary>
public class SavePrintLayoutRequest
{
    public string? Name { get; set; }
    public int FirstPage { get; set; }
    public int LastPage { get; set; }
    public int ColumnsPerPage { get; set; }
    public int LinesPerColumn { get; set; }
    public decimal ColumnWidthEm { get; set; }
    public bool VersePerLine { get; set; }

    /// <summary>Omitted = <c>continuous</c>.</summary>
    public string? BookStart { get; set; }

    public bool EvenPagesLeft { get; set; } = true;
    public bool OpenEstimatedPages { get; set; }

    /// <summary>Chapter numbers stand in the margin like verse numbers, not over two lines of the text.</summary>
    public bool ChapterInMargin { get; set; }

    /// <summary>The first line of a recorded paragraph is indented.</summary>
    public bool IndentParagraphs { get; set; }

    /// <summary>
    /// Chapters in which every verse starts a new line, whatever <see cref="VersePerLine"/> says: ranges of <c>book * 1000 + chapter</c>
    /// separated by spaces, e.g. <c>19001-19150 20010-20029</c>; omitted or empty for none.
    /// </summary>
    public string? VersePerLineChapters { get; set; }

    /// <summary>ISBN-10 or ISBN-13, hyphens and spaces allowed.</summary>
    public List<string?>? Isbns { get; set; }
}

/// <summary>Body of <c>PUT api/printLayouts/{id}</c>: replaces every field and the ISBNs.</summary>
public sealed class UpdatePrintLayoutRequest : SavePrintLayoutRequest
{
    public int Id { get; set; }
}

public sealed class PrintLayoutIdRequest
{
    public int Id { get; set; }
}

/// <summary>Body of a refused request; <see cref="Code"/> is what the frontend translates.</summary>
public sealed class PrintLayoutProblem
{
    public string Code { get; init; } = string.Empty;

    /// <summary>English explanation.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>The ISBN at fault, as entered (<c>isbnFormat</c>, <c>isbnCheckDigit</c>) or as 13 digits (<c>isbnInUse</c>).</summary>
    public string? Isbn { get; init; }

    /// <summary>The other edition of <c>isbnInUse</c>; omitted if the caller may not see it.</summary>
    public int? PrintLayoutId { get; init; }

    public string? PrintLayoutName { get; init; }

    /// <summary>The word at fault (<c>unknownWord</c>, <c>breakDuplicate</c>, <c>breakOutsidePage</c>, <c>columnOrder</c>).</summary>
    public int? HebRefId { get; init; }

    public int? Position { get; init; }

    /// <summary>
    /// <c>columnOrder</c>: page and column of the start that does not fit; <see cref="OtherPage"/> and <see cref="OtherColumn"/> name the
    /// recorded start it contradicts (omitted if it is the beginning or the end of the text).
    /// </summary>
    public int? Page { get; init; }

    public int? Column { get; init; }
    public int? OtherPage { get; init; }
    public int? OtherColumn { get; init; }

    /// <summary><c>recordedPagesOutside</c>: how many recorded pages would not fit the changed page range, columns or lines.</summary>
    public int? Pages { get; init; }

    /// <summary><c>stale</c>: the page as it is now.</summary>
    public PrintPageResponse? Current { get; init; }
}

/// <summary>Answer of <c>GET api/printLayouts/{id}/columns</c> (roadmap 0040.9): the start of every column, by page and column.</summary>
public sealed class PrintLayoutColumnsResponse
{
    public int PrintLayoutId { get; init; }
    public IReadOnlyList<PrintColumnResponse> Columns { get; init; } = [];

    /// <summary>
    /// Recorded columns that have no place in the edition (outside the page range, or a second column of a one-column edition) and are
    /// therefore not listed; omitted if there is none.
    /// </summary>
    public int? Unplaced { get; init; }

    /// <summary>Recorded paragraphs of all pages in reading order; omitted if there is none.</summary>
    public IReadOnlyList<PrintBreakResponse>? Breaks { get; init; }

    /// <summary>The pages that end early; omitted if there is none.</summary>
    public IReadOnlyList<PrintLineCountResponse>? LineCounts { get; init; }
}

/// <summary>A new paragraph before a word (roadmap 0040.11).</summary>
public sealed class PrintBreakResponse
{
    public int HebRefId { get; init; }
    public int Position { get; init; }

    /// <summary>1 to 6; omitted for none.</summary>
    public int? EmptyLinesBefore { get; init; }
}

public sealed class PrintLineCountResponse
{
    public int Page { get; init; }
    public int LineCount { get; init; }
}

/// <summary>The first word of one column.</summary>
public sealed class PrintColumnResponse
{
    public int Page { get; init; }
    public int Column { get; init; }

    /// <summary>Elb1871 verse of the first word.</summary>
    public int HebRefId { get; init; }

    /// <summary><c>PositionInVerse</c> of the first word in the Elb1871 verse.</summary>
    public int Position { get; init; }

    /// <summary>False for a recorded column, true for a computed one.</summary>
    public bool Estimated { get; init; }

    /// <summary>
    /// True for a recorded column a maintainer should look at: the word is gone or no longer matches the quoted word, or the start
    /// contradicts other recorded columns; omitted otherwise.
    /// </summary>
    public bool? Check { get; init; }
}
