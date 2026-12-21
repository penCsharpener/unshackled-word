using UnshackledWord.Infrastructure.Seed;

namespace UnshackledWord.Infrastructure.Tests.Seed;

public class Elb1871WordParserTests
{
    private const string Rev2220 = "Revelation$22:20 || Revelation$22:20 || Amen; komm, Herr Jesus!";
    private const string Rev2221 = "Revelation$22:21 || Revelation$22:21 || Die Gnade sei mit allen Heiligen!";

    [Fact]
    public void Parse_ShouldKeepTheLastVerse()
    {
        var words = Elb1871WordParser.Parse([Rev2220, Rev2221]);

        words.Where(w => w.HebRefId == 66022021).Select(w => w.WordInContext).ShouldBe(["Die", "Gnade", "sei", "mit", "allen", "Heiligen!"]);
        words.Select(w => w.Id).ShouldBe(Enumerable.Range(1, 10));
    }

    [Fact]
    public void Parse_ShouldJoinTwoLinesOfOneVerse()
    {
        var words = Elb1871WordParser.Parse([Rev2220, Rev2220, Rev2221]);

        words.Where(w => w.HebRefId == 66022020).Select(w => w.PositionInVerse).ShouldBe(Enumerable.Range(1, 8));
        words.Count(w => w.HebRefId == 66022021).ShouldBe(6);
    }

    [Fact]
    public void Parse_ShouldReturnEveryVerseOfTheExport()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "UnshackledWord.slnx")))
        {
            root = root.Parent;
        }

        var words = Elb1871WordParser.Parse(File.ReadAllLines(Path.Combine(root.FullName, "assets", "elberfelder1871-theword-export.txt")));

        words.Count.ShouldBe(722_753);
        words.Select(w => w.HebRefId).Distinct().Count().ShouldBe(31_169);
    }
}
