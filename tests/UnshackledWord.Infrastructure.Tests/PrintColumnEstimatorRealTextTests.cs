using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Infrastructure.Seed;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0040.9: properties of the page estimate over the real Elb1871 words of <c>assets/</c>.</summary>
public class PrintColumnEstimatorRealTextTests
{
    private static readonly Lazy<PrintBibleText> Bible = new(() =>
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "UnshackledWord.slnx"))) root = root.Parent;

        var words = Elb1871WordParser.Parse(File.ReadAllLines(Path.Combine(root.FullName, "assets", "elberfelder1871-theword-export.txt")));

        return PrintBibleText.Create(words.OrderBy(w => w.HebRefId).ThenBy(w => w.PositionInVerse)
            .Select(w => new PrintTextWord(w.HebRefId, w.PositionInVerse, w.WordInContext)));
    });

    public static TheoryData<int, int, int, string, bool> Editions => new()
    {
        { 1, 1312, 2, "continuous", true },
        { 1, 1312, 2, "newPage", true },
        { 1, 1312, 2, "newLeftPage", true },
        { 5, 2400, 1, "newLeftPage", false },
        { 1, 60, 2, "newLeftPage", true },
        { 1, 10_000, 2, "newPage", true },
    };

    [Theory]
    [MemberData(nameof(Editions))]
    public void EveryColumn_ShouldStartAtALaterRealWord_FromGenesisToRevelation(int first, int last, int columns, string bookStart, bool evenLeft)
    {
        var text = Bible.Value;
        var edition = new PrintColumnEstimator.Edition(first, last, columns, bookStart, evenLeft);

        var result = PrintColumnEstimator.Estimate(text, edition, []);

        result.Columns.Count.ShouldBe((last - first + 1) * columns);
        (result.Columns[0].Page, result.Columns[0].Column, result.Columns[0].HebRefId, result.Columns[0].Position).ShouldBe((first, 1, 1_001_001, 1));
        (result.Columns[^1].Page, result.Columns[^1].Column).ShouldBe((last, columns));
        result.Columns[^1].HebRefId.ShouldBeGreaterThan(66_000_000);
        var indexes = result.Columns.Select(c => text.Find(c.HebRefId, c.Position)).ToList();
        indexes.ShouldAllBe(i => i.Exact);
        indexes.Zip(indexes.Skip(1)).ShouldAllBe(pair => pair.First.Index < pair.Second.Index);

        // 60 pages cannot hold 65 book starts
        if (bookStart == "continuous" || last - first < 100) return;

        var at = result.Columns.ToDictionary(c => (c.HebRefId, c.Position));
        foreach (var start in text.BookStarts)
        {
            var column = at[(text.HebRefId(start), text.Position(start))];
            column.Column.ShouldBe(1);
            if (bookStart == "newLeftPage" && start > 0) (column.Page % 2 == 0).ShouldBe(evenLeft);
        }
    }

    [Fact]
    public void RecordedColumns_ShouldBeReturnedUnchanged_AndMoveOnlyTheEstimate()
    {
        var text = Bible.Value;
        var edition = new PrintColumnEstimator.Edition(1, 1312, 2, "newLeftPage", true);
        var random = new Random(40);
        var estimate = PrintColumnEstimator.Estimate(text, edition, []).Columns;
        var recorded = new List<RecordedColumn>();
        // every 37th column, a few words off the estimate
        for (var slot = 37; slot < estimate.Count - 1; slot += 37)
        {
            var index = text.Find(estimate[slot].HebRefId, estimate[slot].Position).Index + random.Next(0, 40);
            recorded.Add(new RecordedColumn(estimate[slot].Page, estimate[slot].Column, text.HebRefId(index), text.Position(index), text.Word(index)));
        }

        var columns = PrintColumnEstimator.Estimate(text, edition, recorded).Columns;

        columns.Where(c => !c.Estimated).Select(c => (c.Page, c.Column, c.HebRefId, c.Position))
            .ShouldBe(recorded.Select(c => (c.Page, c.Column, c.HebRefId, c.Position)));
        columns.ShouldAllBe(c => c.Check == null);
        var indexes = columns.Select(c => text.Find(c.HebRefId, c.Position).Index).ToList();
        indexes.Zip(indexes.Skip(1)).ShouldAllBe(pair => pair.First < pair.Second);
    }
}
