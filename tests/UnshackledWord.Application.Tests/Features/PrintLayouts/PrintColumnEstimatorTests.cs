using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Tests.Features.PrintLayouts;

/// <summary>Roadmap 0040.9: the page estimate on small made-up texts. Every word is "abc", so characters and words go together.</summary>
public class PrintColumnEstimatorTests
{
    /// <summary>Books of the given word counts, one verse of ten words after the other.</summary>
    private static PrintBibleText Text(params int[] books) => PrintBibleText.Create(books.SelectMany((words, book) =>
        Enumerable.Range(0, words).Select(i => new PrintTextWord((book + 1) * 1_000_000 + 1_000 + i / 10 + 1, i % 10 + 1, "abc"))));

    private static PrintColumnEstimator.Result Estimate(PrintBibleText text, int first, int last, int columns = 2,
        string bookStart = "continuous", bool evenLeft = true, params RecordedColumn[] recorded) =>
        PrintColumnEstimator.Estimate(text, new PrintColumnEstimator.Edition(first, last, columns, bookStart, evenLeft), recorded);

    /// <summary>The recorded column that starts at word <paramref name="index"/> of a one-book text.</summary>
    private static RecordedColumn At(int page, int column, int index, string quoted = "abc") =>
        new(page, column, 1_001_000 + index / 10 + 1, index % 10 + 1, quoted);

    private static int Index(PrintBibleText text, PrintColumnResponse column) => text.Find(column.HebRefId, column.Position).Index;

    private static List<int> Indexes(PrintBibleText text, PrintColumnEstimator.Result result) => result.Columns.Select(c => Index(text, c)).ToList();

    [Fact]
    public void WithoutRecordedColumns_ShouldDivideEvenly_FromFirstToLastPage()
    {
        var text = Text(100);

        var result = Estimate(text, 3, 7);

        Indexes(text, result).ShouldBe([0, 10, 20, 30, 40, 50, 60, 70, 80, 90]);
        result.Columns[0].ShouldSatisfyAllConditions(c => c.Page.ShouldBe(3), c => c.Column.ShouldBe(1), c => c.HebRefId.ShouldBe(1_001_001),
            c => c.Position.ShouldBe(1));
        (result.Columns[^1].Page, result.Columns[^1].Column).ShouldBe((7, 2));
        result.Columns.ShouldAllBe(c => c.Estimated && c.Check == null);
        result.Unplaced.ShouldBe(0);
    }

    [Fact]
    public void Characters_NotWords_ShouldBeDivided()
    {
        // ten words of 19 characters, then a hundred of 1
        var text = PrintBibleText.Create(Enumerable.Range(0, 110)
            .Select(i => new PrintTextWord(1_001_001, i + 1, i < 10 ? new string('a', 19) : "a")));

        Estimate(text, 1, 1).Columns[1].Position.ShouldBe(11);
    }

    [Fact]
    public void Gap_ShouldBeDividedEvenly_AndBothEndsRescaled()
    {
        var text = Text(1000);

        // 10 columns; recorded: page 2 (slot 2) at word 100 and page 4 (slot 6) at word 500
        var result = Estimate(text, 1, 5, recorded: [At(2, 1, 100), At(4, 1, 500)]);

        Indexes(text, result)[2].ShouldBe(100);
        Indexes(text, result)[6].ShouldBe(500);
        Indexes(text, result).ShouldBe([0, 50, 100, 200, 300, 400, 500, 625, 750, 875]);
        result.Columns.Where(c => !c.Estimated).Select(c => (c.Page, c.Column, c.Check)).ShouldBe([(2, 1, null), (4, 1, null)]);
    }

    [Fact]
    public void OneColumnPerPage_ShouldNumberEveryPageOnce()
    {
        var text = Text(100);

        var result = Estimate(text, 1, 4, columns: 1, recorded: [At(1, 2, 5), At(3, 1, 70)]);

        result.Columns.Select(c => (c.Page, c.Column)).ShouldBe([(1, 1), (2, 1), (3, 1), (4, 1)]);
        Indexes(text, result).ShouldBe([0, 35, 70, 85]);
        result.Unplaced.ShouldBe(1);
    }

    [Theory]
    [InlineData("newPage", true)]
    [InlineData("newLeftPage", true)]
    [InlineData("newLeftPage", false)]
    [InlineData("newRightPage", true)]
    [InlineData("newRightPage", false)]
    public void BookStart_ShouldPutEveryBookOnAnAllowedColumn(string bookStart, bool evenLeft)
    {
        // four books, two columns, pages 1 to 8 (16 columns); page 1 is column 0 and 1
        var text = Text(130, 170, 140, 160);

        var result = Estimate(text, 1, 8, bookStart: bookStart, evenLeft: evenLeft);
        var indexes = Indexes(text, result);

        foreach (var start in text.BookStarts.Skip(1))
        {
            var column = result.Columns[indexes.IndexOf(start)];
            column.Column.ShouldBe(1);
            if (bookStart == "newLeftPage") (column.Page % 2 == 0).ShouldBe(evenLeft);
            if (bookStart == "newRightPage") (column.Page % 2 == 0).ShouldBe(!evenLeft);
        }

        indexes.ShouldBe(indexes.Order().Distinct());
        indexes.Count.ShouldBe(16);
    }

    [Fact]
    public void BookStart_WithTooFewLeftPages_ShouldFallBackToNewPage()
    {
        var text = Text(100, 100, 100);

        // pages 1 to 3: one left page only, but two later books
        var result = Estimate(text, 1, 3, bookStart: "newLeftPage");

        Indexes(text, result).ShouldBe([0, 50, 100, 150, 200, 250]);
        result.Columns[2].ShouldSatisfyAllConditions(c => c.Page.ShouldBe(2), c => c.Column.ShouldBe(1));
    }

    [Fact]
    public void BookStart_WithTooFewPages_ShouldBeContinuous()
    {
        var text = Text(10, 10, 80);

        var result = Estimate(text, 1, 2, bookStart: "newPage");

        Indexes(text, result).ShouldBe([0, 25, 50, 75]);
    }

    [Fact]
    public void RecordedBookStart_ShouldStayAsRecorded_AndOnlyTheOtherBooksMove()
    {
        var text = Text(100, 100, 100);
        var recorded = new RecordedColumn(2, 2, 2_001_001, 1, "abc");

        var result = Estimate(text, 1, 6, bookStart: "newPage", recorded: recorded);

        (result.Columns[3].HebRefId, result.Columns[3].Estimated, result.Columns[3].Check).ShouldBe((2_001_001, false, null));
        var third = result.Columns.Single(c => c.HebRefId == 3_001_001 && c.Position == 1);
        third.Column.ShouldBe(1);
    }

    [Fact]
    public void RecordedColumnsOutsideThePageRange_ShouldBeUnplaced_AndNotUsed()
    {
        var text = Text(100);

        var result = Estimate(text, 3, 4, recorded: [At(2, 1, 5), At(5, 1, 90)]);

        Indexes(text, result).ShouldBe([0, 25, 50, 75]);
        result.Columns.ShouldAllBe(c => c.Estimated);
        result.Unplaced.ShouldBe(2);
    }

    [Theory]
    [InlineData("abc", null)]
    [InlineData("abc,", null)] // punctuation does not count
    [InlineData("abd", true)]
    public void QuotedWordThatNoLongerMatches_ShouldMarkTheEntry_AndKeepThePlace(string quoted, bool? check)
    {
        var text = Text(100);

        var column = Estimate(text, 1, 2, recorded: At(2, 1, 60, quoted)).Columns[2];

        (Index(text, column), column.Estimated, column.Check).ShouldBe((60, false, check));
    }

    [Fact]
    public void RecordedWordThatIsGone_ShouldGiveTheNearestRealWord_Marked()
    {
        var text = Text(100);

        // position 14 of a verse of ten words, and a verse that does not exist
        var result = Estimate(text, 1, 2, columns: 2, recorded:
            [new RecordedColumn(1, 2, 1_001_003, 14, "abc"), new RecordedColumn(2, 1, 1_001_099, 1, "abc")]);

        (result.Columns[1].HebRefId, result.Columns[1].Position, result.Columns[1].Check).ShouldBe((1_001_003, 10, true));
        // nothing follows the missing verse: the last word, which leaves no word for the fourth column
        (result.Columns[2].HebRefId, result.Columns[2].Position, result.Columns[2].Check).ShouldBe((1_001_010, 10, true));
        result.Columns[3].Estimated.ShouldBeTrue();
        Index(text, result.Columns[3]).ShouldBeGreaterThan(Index(text, result.Columns[1]));
    }

    [Fact]
    public void RecordedColumnOutOfOrder_ShouldBeListedAsStored_Marked_AndIgnored()
    {
        var text = Text(1000);

        var result = Estimate(text, 1, 5, recorded: [At(1, 2, 100), At(2, 1, 200), At(3, 1, 50), At(4, 1, 600)]);

        (Index(text, result.Columns[4]), result.Columns[4].Estimated, result.Columns[4].Check).ShouldBe((50, false, true));
        Indexes(text, result).ShouldBe([0, 100, 200, 300, 50, 500, 600, 700, 800, 900]);
    }

    [Fact]
    public void FewerWordsThanColumnsInAGap_ShouldDropOneOfTheTwo_AndStayStrictlyIncreasing()
    {
        var text = Text(100);

        // 9 columns apart, 3 words apart
        var result = Estimate(text, 1, 5, recorded: [At(1, 1, 40), At(5, 2, 43)]);
        var indexes = Indexes(text, result);

        result.Columns.Count(c => c.Check == true).ShouldBe(1);
        indexes.Where((_, i) => result.Columns[i].Check != true).ShouldBeInOrder(SortDirection.Ascending);
        indexes.Where((_, i) => result.Columns[i].Check != true).ShouldBeUnique();
    }

    [Fact]
    public void ExactlyAsManyWordsAsColumnsInAGap_ShouldUseEveryWord()
    {
        var text = Text(100);

        var result = Estimate(text, 1, 3, recorded: [At(1, 2, 40), At(3, 2, 44)]);

        Indexes(text, result).ShouldBe([0, 40, 41, 42, 43, 44]);
        result.Columns.ShouldAllBe(c => c.Check == null);
    }

    [Fact]
    public void FewerWordsThanColumns_ShouldGiveOneColumnPerWord()
    {
        var text = Text(3);

        var result = Estimate(text, 1, 4, bookStart: "newLeftPage");

        Indexes(text, result).ShouldBe([0, 1, 2]);
    }

    [Fact]
    public void EmptyText_ShouldGiveNoColumns() => Estimate(Text(), 1, 4, recorded: At(1, 1, 0)).Columns.ShouldBeEmpty();
}
