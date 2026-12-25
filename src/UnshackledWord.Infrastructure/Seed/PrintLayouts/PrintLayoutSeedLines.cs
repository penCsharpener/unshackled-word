using CsvHelper.Configuration;

namespace UnshackledWord.Infrastructure.Seed.PrintLayouts;

/// <summary>
/// One line of <c>print-layouts/editions.csv</c> (roadmap 0040.14). All fields are text, so that a bad value skips its line and not the file.
/// <see cref="Key"/> is the identity of the edition in every installation.
/// </summary>
public sealed class PrintEditionSeedLine
{
    public string? Key { get; set; }
    public string? Name { get; set; }
    public string? FirstPage { get; set; }
    public string? LastPage { get; set; }
    public string? ColumnsPerPage { get; set; }
    public string? LinesPerColumn { get; set; }
    public string? ColumnWidthEm { get; set; }
    public string? VersePerLine { get; set; }
    public string? BookStart { get; set; }
    public string? EvenPagesLeft { get; set; }
    public string? OpenEstimatedPages { get; set; }

    /// <summary>ISBN-13s, sorted, separated by spaces.</summary>
    public string? Isbns { get; set; }

    /// <summary>This and the following ones are missing in files from before 0.25.22: then they are off.</summary>
    public string? ChapterInMargin { get; set; }

    public string? IndentParagraphs { get; set; }

    /// <summary>Ranges of <c>book * 1000 + chapter</c>, separated by spaces.</summary>
    public string? VersePerLineChapters { get; set; }
}

public sealed class PrintEditionSeedLineMap : ClassMap<PrintEditionSeedLine>
{
    public PrintEditionSeedLineMap()
    {
        Map(x => x.Key).Index(0).Name("key");
        Map(x => x.Name).Index(1).Name("name");
        Map(x => x.FirstPage).Index(2).Name("firstPage");
        Map(x => x.LastPage).Index(3).Name("lastPage");
        Map(x => x.ColumnsPerPage).Index(4).Name("columnsPerPage");
        Map(x => x.LinesPerColumn).Index(5).Name("linesPerColumn");
        Map(x => x.ColumnWidthEm).Index(6).Name("columnWidthEm");
        Map(x => x.VersePerLine).Index(7).Name("versePerLine");
        Map(x => x.BookStart).Index(8).Name("bookStart");
        Map(x => x.EvenPagesLeft).Index(9).Name("evenPagesLeft");
        Map(x => x.OpenEstimatedPages).Index(10).Name("openEstimatedPages");
        Map(x => x.Isbns).Index(11).Name("isbns");
        Map(x => x.ChapterInMargin).Index(12).Name("chapterInMargin").Optional();
        Map(x => x.IndentParagraphs).Index(13).Name("indentParagraphs").Optional();
        Map(x => x.VersePerLineChapters).Index(14).Name("versePerLineChapters").Optional();
    }
}

/// <summary>One recorded page of <c>print-layouts/pages.csv</c>: its line count and the first word of each of its columns.</summary>
public sealed class PrintPageSeedLine
{
    public string? Key { get; set; }
    public string? Page { get; set; }
    public string? LineCount { get; set; }
    public string? Column1HebRefId { get; set; }
    public string? Column1Position { get; set; }
    public string? Column1Word { get; set; }
    public string? Column2HebRefId { get; set; }
    public string? Column2Position { get; set; }
    public string? Column2Word { get; set; }
}

public sealed class PrintPageSeedLineMap : ClassMap<PrintPageSeedLine>
{
    public PrintPageSeedLineMap()
    {
        Map(x => x.Key).Index(0).Name("key");
        Map(x => x.Page).Index(1).Name("page");
        Map(x => x.LineCount).Index(2).Name("lineCount");
        Map(x => x.Column1HebRefId).Index(3).Name("column1HebRefId");
        Map(x => x.Column1Position).Index(4).Name("column1Position");
        Map(x => x.Column1Word).Index(5).Name("column1Word");
        Map(x => x.Column2HebRefId).Index(6).Name("column2HebRefId");
        Map(x => x.Column2Position).Index(7).Name("column2Position");
        Map(x => x.Column2Word).Index(8).Name("column2Word");
    }
}

/// <summary>One paragraph of <c>print-layouts/breaks.csv</c>.</summary>
public sealed class PrintBreakSeedLine
{
    public string? Key { get; set; }
    public string? HebRefId { get; set; }
    public string? Position { get; set; }
    public string? EmptyLinesBefore { get; set; }
    public string? Word { get; set; }
}

public sealed class PrintBreakSeedLineMap : ClassMap<PrintBreakSeedLine>
{
    public PrintBreakSeedLineMap()
    {
        Map(x => x.Key).Index(0).Name("key");
        Map(x => x.HebRefId).Index(1).Name("hebRefId");
        Map(x => x.Position).Index(2).Name("position");
        Map(x => x.EmptyLinesBefore).Index(3).Name("emptyLinesBefore");
        Map(x => x.Word).Index(4).Name("word");
    }
}

/// <summary>The three files of the seed.</summary>
public sealed record PrintLayoutSeedFiles(List<PrintEditionSeedLine> Editions, List<PrintPageSeedLine> Pages, List<PrintBreakSeedLine> Breaks);
