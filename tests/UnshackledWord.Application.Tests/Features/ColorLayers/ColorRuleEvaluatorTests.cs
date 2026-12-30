using System.Text.RegularExpressions;
using Shouldly;
using UnshackledWord.Application.Features.ColorLayers;
using Xunit;

namespace UnshackledWord.Application.Tests.Features.ColorLayers;

public sealed class ColorRuleEvaluatorTests
{
    [Theory]
    [InlineData("H0779", "H0779")]
    [InlineData("H0779 H0778 H7045", "H(?:077[89]|7045)")]
    [InlineData("H0779 G0266", "(?:G0266|H0779)")]
    [InlineData("H0779 H07791", "H0779")]
    public void The_pattern_writes_common_beginnings_once(string keys, string pattern) =>
        ColorRuleEvaluator.AnyOf(keys.Split(' ')).ShouldBe(pattern);

    [Fact]
    public void The_pattern_finds_exactly_the_keys()
    {
        var keys = Enumerable.Range(1, 9000).Where(i => i % 7 == 0 || i % 11 == 0).Select(i => $"H{i:0000}").ToHashSet();
        var pattern = new Regex(ColorRuleEvaluator.AnyOf(keys));

        Enumerable.Range(1, 9000).Select(i => $"H{i:0000}").Where(k => pattern.IsMatch($"H9009/{{{k}G}}")).ShouldBe(keys);
    }
}
