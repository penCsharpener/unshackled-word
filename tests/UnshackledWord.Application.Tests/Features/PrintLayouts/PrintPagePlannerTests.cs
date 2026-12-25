using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Tests.Features.PrintLayouts;

/// <summary>
/// Roadmap 0040.10 and 0040.11: what a save of one page accepts and changes. 40 words of equal length in two verses, pages 1 to 4 with two
/// columns, so an edition without records has a column every 5 words.
/// </summary>
public class PrintPagePlannerTests
{
    private const int Verse1 = 1_001_001;
    private const int Verse2 = 1_001_002;

    private static readonly PrintBibleText Text = PrintBibleText.Create(
        Enumerable.Range(0, 40).Select(i => new PrintTextWord(i < 20 ? Verse1 : Verse2, i % 20 + 1, "w" + (i + 10))));

    private static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static PrintLayout Layout(int columns = 2) =>
        new(3, new PrintLayoutData("A", 1, 4, columns, 50, 20m, false, "continuous", true, false, [], "active"), 1, 0, At);

    private static PrintRecorded Recorded(IEnumerable<RecordedColumn>? columns = null, IEnumerable<RecordedBreak>? breaks = null,
        IEnumerable<RecordedPage>? pages = null) => new([.. columns ?? []], [.. breaks ?? []], [.. pages ?? []]);

    private static (int Verse, int Position) At0(int index) => (index < 20 ? Verse1 : Verse2, index % 20 + 1);

    private static PrintPageColumnRequest Column(int column, int index) => new() { Column = column, HebRefId = At0(index).Verse, Position = At0(index).Position };

    private static PrintPageBreakRequest Break(int index, int emptyLines = 0) =>
        new() { HebRefId = At0(index).Verse, Position = At0(index).Position, EmptyLinesBefore = emptyLines };

    private static PrintWordRequest Word(int index) => new() { HebRefId = At0(index).Verse, Position = At0(index).Position };

    private static RecordedColumn Stored(int page, int column, int index) => new(page, column, At0(index).Verse, At0(index).Position, "w" + (index + 10));

    private static PrintPagePlan Save(int page, PrintPageContent content, PrintRecorded? recorded = null, int columns = 2) =>
        PrintPagePlanner.Save(Text, Layout(columns), recorded ?? Recorded(), page, content);

    private static PrintRecorded After(PrintPagePlan plan, int page) => Recorded(
        plan.After!.NextPage is { } next ? plan.After.Columns.Append(next) : plan.After.Columns,
        plan.After.Breaks,
        plan.HasData ? [new RecordedPage(page, plan.After.LineCount, At)] : []);

    private static int Index(int verse, int position) => Text.Find(verse, position).Index;

    [Fact]
    public void Page_WithTwoParagraphsAnd38Lines_ShouldComeBackUnchanged_WithTheQuotedWordsOfOurText()
    {
        var plan = Save(2, new PrintPageContent
        {
            Columns = [Column(1, 11), Column(2, 17)], Breaks = [Break(13), Break(19, 2)], LineCount = 38, NextPage = Word(23),
        });

        plan.Status.ShouldBe(PrintLayoutStatus.Ok);
        var page = PrintPagePlanner.Describe(Text, Layout(), After(plan, 2), 2);

        page.LineCount.ShouldBe(38);
        page.UpdatedAt.ShouldBe(At);
        page.Columns.Select(c => (c.Column, Index(c.HebRefId, c.Position), c.QuotedWord, c.Estimated))
            .ShouldBe([(1, 11, "w21", false), (2, 17, "w27", false)]);
        page.NextPage!.Estimated.ShouldBeFalse();
        Index(page.NextPage.HebRefId, page.NextPage.Position).ShouldBe(23);
        page.Breaks.Select(b => (Index(b.HebRefId, b.Position), b.EmptyLinesBefore, b.QuotedWord, b.Check))
            .ShouldBe([(13, 0, "w23", null), (19, 2, "w29", null)]);
    }

    [Fact]
    public void SavedPage_ShouldShiftTheEstimateOfItsNeighbours()
    {
        var page = PrintPagePlanner.Describe(Text, Layout(), Recorded([Stored(2, 1, 20), Stored(2, 2, 25)]), 1);

        page.Columns.Select(c => Index(c.HebRefId, c.Position)).ShouldBe([0, 10]);
        page.Columns.ShouldAllBe(c => c.Estimated);
        Index(page.NextPage!.HebRefId, page.NextPage.Position).ShouldBe(20);
    }

    [Theory]
    // the right column before, or at, the left one
    [InlineData(12, 11, null)]
    [InlineData(12, 12, null)]
    // the next page before the right column
    [InlineData(10, 15, 14)]
    // before the recorded page 1 (its right column is word 8), and after the recorded page 4 (its left column is word 30)
    [InlineData(8, 15, null)]
    [InlineData(10, 30, null)]
    // too few words left for the columns up to the end of the text
    [InlineData(10, 29, null)]
    public void Columns_ThatDoNotGrow_ShouldBeRefused(int left, int right, int? next)
    {
        var recorded = Recorded([Stored(1, 2, 8), Stored(4, 1, 30)]);

        var plan = Save(2, new PrintPageContent { Columns = [Column(1, left), Column(2, right)], NextPage = next is { } n ? Word(n) : null }, recorded);

        plan.Status.ShouldBe(PrintLayoutStatus.Invalid);
        plan.Problem!.Code.ShouldBe("columnOrder");
        plan.Problem.Page.ShouldNotBeNull();
    }

    [Fact]
    public void RightColumnBeforeTheLeftOne_ShouldNameBoth()
    {
        var problem = Save(2, new PrintPageContent { Columns = [Column(1, 12), Column(2, 11)] }).Problem!;

        (problem.Page, problem.Column, problem.OtherPage, problem.OtherColumn).ShouldBe((2, 1, 2, 2));
    }

    public static TheoryData<string, int, PrintPageContent> Refused() => new()
    {
        { "pageOutOfRange", 0, new() },
        { "pageOutOfRange", 5, new() },
        { "pageOutOfRange", 4, new() { NextPage = Word(39) } },
        { "column", 2, new() { Columns = [Column(3, 10)] } },
        { "column", 2, new() { Columns = [Column(1, 10), Column(1, 11)] } },
        { "column", 2, new() { Columns = [null] } },
        { "unknownWord", 2, new() { Columns = [new() { Column = 1, HebRefId = Verse1, Position = 21 }] } },
        { "unknownWord", 2, new() { NextPage = new() { HebRefId = 2_001_001, Position = 1 } } },
        { "unknownWord", 2, new() { Breaks = [null] } },
        { "firstColumn", 1, new() { Columns = [Column(1, 1)] } },
        { "lineCount", 2, new() { LineCount = 0 } },
        { "lineCount", 2, new() { LineCount = 51 } },
        { "emptyLines", 2, new() { Breaks = [Break(11, 7)] } },
        { "emptyLines", 2, new() { Breaks = [Break(11, -1)] } },
        { "breakDuplicate", 2, new() { Breaks = [Break(11), Break(11, 1)] } },
        // page 2 is estimated as the words 10 to 19
        { "breakOutsidePage", 2, new() { Breaks = [Break(9)] } },
        { "breakOutsidePage", 2, new() { Breaks = [Break(20)] } },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void BadContent_ShouldBeRefused(string code, int page, PrintPageContent content)
    {
        var plan = Save(page, content);

        plan.Status.ShouldBe(PrintLayoutStatus.Invalid);
        plan.Problem!.Code.ShouldBe(code);
    }

    [Fact]
    public void FirstPage_AndAOneColumnEdition_ShouldAcceptTheirColumns()
    {
        Save(1, new PrintPageContent { Columns = [Column(1, 0), Column(2, 4)] }).Status.ShouldBe(PrintLayoutStatus.Ok);
        Save(2, new PrintPageContent { Columns = [Column(2, 14)] }, columns: 1).Problem!.Code.ShouldBe("column");
    }

    [Fact]
    public void Save_ShouldReplaceThePageParagraphs_AndKeepThoseOfOtherPages()
    {
        var recorded = Recorded(
            [Stored(2, 1, 10), Stored(3, 1, 20)],
            [new RecordedBreak(Verse1, 5, 1, "w14"), new RecordedBreak(Verse1, 13, 1, "w22"), new RecordedBreak(Verse2, 5, 1, "w34")]);

        var plan = Save(2, new PrintPageContent { Columns = [Column(1, 10)], Breaks = [Break(15, 3)] }, recorded);

        plan.Before!.Breaks.Select(b => Index(b.HebRefId, b.Position)).ShouldBe([12]);
        plan.After!.Breaks.Select(b => (Index(b.HebRefId, b.Position), b.EmptyLinesBefore)).ShouldBe([(15, 3)]);
        // the next page was not sent, so it stays
        plan.After.NextPage.ShouldBe(Stored(3, 1, 20));
    }

    [Fact]
    public void Save_MovingTheNextPage_ShouldKeepTheParagraphsHandedOver()
    {
        var recorded = Recorded([Stored(2, 1, 10), Stored(3, 1, 20)], [new RecordedBreak(Verse1, 17, 1, "w26")]);

        var plan = Save(2, new PrintPageContent { Columns = [Column(1, 10)], NextPage = Word(15) }, recorded);

        plan.After!.Breaks.Select(b => Index(b.HebRefId, b.Position)).ShouldBe([16]);
    }

    [Fact]
    public void Clear_ShouldRemoveThePage_AndLeaveTheNextStart()
    {
        var recorded = Recorded(
            [Stored(2, 1, 11), Stored(2, 2, 16), Stored(3, 1, 23)],
            [new RecordedBreak(Verse1, 13, 1, "w22"), new RecordedBreak(Verse2, 8, 0, "w37")],
            [new RecordedPage(2, 38, At)]);

        var plan = PrintPagePlanner.Clear(Text, Layout(), recorded, 2);

        plan.HasData.ShouldBeFalse();
        plan.After!.LineCount.ShouldBeNull();
        plan.After.Columns.ShouldBeEmpty();
        plan.After.NextPage.ShouldBe(Stored(3, 1, 23));
        plan.Before!.Breaks.Select(b => Index(b.HebRefId, b.Position)).ShouldBe([12]);
        plan.After.Breaks.ShouldBeEmpty();
    }

    [Fact]
    public void Describe_AWordThatNoLongerMatches_ShouldBeMarked()
    {
        var recorded = Recorded([Stored(2, 1, 11) with { QuotedWord = "other" }], [new RecordedBreak(Verse1, 13, 1, "gone")]);

        var page = PrintPagePlanner.Describe(Text, Layout(), recorded, 2);

        page.Columns[0].Check.ShouldBe(true);
        page.Columns[0].QuotedWord.ShouldBe("other");
        page.Columns[1].Check.ShouldBeNull();
        page.Breaks.ShouldHaveSingleItem().Check.ShouldBe(true);
    }
}
