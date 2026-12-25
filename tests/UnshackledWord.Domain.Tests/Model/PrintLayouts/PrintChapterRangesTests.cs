using UnshackledWord.Domain.Models.PrintLayouts;

namespace UnshackledWord.Domain.Tests.Model.PrintLayouts;

public class PrintChapterRangesTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("  ", "")]
    [InlineData("19001-19150", "19001-19150")]
    [InlineData("20012 19003 20010-20011  19001-19003", "19001-19003 20010-20012")]
    [InlineData("1050 2001", "1050 2001")]
    public void TryNormalize_ShouldSortAndMerge(string? input, string expected)
    {
        PrintChapterRanges.TryNormalize(input, out var normalized).ShouldBeTrue();
        normalized.ShouldBe(expected);
    }

    [Theory]
    [InlineData("?")]
    [InlineData("19000")]
    [InlineData("19151")]
    [InlineData("67001")]
    [InlineData("999")]
    [InlineData("19005-19003")]
    [InlineData("19150-20001")]
    [InlineData("19001-19002-19003")]
    [InlineData("-19001")]
    public void TryNormalize_ShouldRefuseWhatIsNoChapter(string input) => PrintChapterRanges.TryNormalize(input, out _).ShouldBeFalse();
}
