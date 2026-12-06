using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0034.9: the database-free parts of the composition run (batch size, token estimate, answer text, dictionary key, request languages).</summary>
public class CompositionRunStaticTests
{
    [Theory]
    [InlineData(null, 25)]
    [InlineData(0, 25)]
    [InlineData(1, 1)]
    [InlineData(200, 200)]
    [InlineData(201, 25)]
    public void EffectiveBatchSize_FallsBackToTheDefault(int? stored, int expected) => CompositionRunExecutor.EffectiveBatchSize(stored).ShouldBe(expected);

    [Theory]
    [InlineData("greek", 2)]
    [InlineData("Hebrew", 0)]
    [InlineData("aramaic", 1)]
    public void LanguageId_ReadsTheRequestLanguage(string language, int expected) => CompositionRunService.LanguageId(language).ShouldBe(expected);

    [Theory]
    [InlineData("latin")]
    [InlineData("")]
    [InlineData(null)]
    public void LanguageId_RejectsAnythingElse(string? language) => CompositionRunService.LanguageId(language).ShouldBeNull();

    [Theory]
    [InlineData("G0094", "G0094")]
    [InlineData("G3624G", "G3624")]
    [InlineData("H1254A", "H1254")]
    [InlineData("G20194", "G20194")]
    [InlineData("G94", "G0094")]
    public void BaseKey_IsTheDictionaryKey(string key, string expected) => CompositionRunRepository.BaseKey(key).ShouldBe(expected);

    [Fact]
    public void EstimatePackageTokens_GrowsWithTheBatch_AndCountsTheRealPackage()
    {
        var one = new CompositionInput("G0094", CompositionLanguage.Greek, "ἄδικος", Derivation: "from G1 and G2");
        var two = new[] { one, one with { Key = "G0095", Candidates = [new CompositionCandidate("G1342", "δίκαιος", "just", null, "strongs-number")] } };

        CompositionRunExecutor.EstimatePackageTokens(CompositionLanguage.Greek, [one]).ShouldBeGreaterThan(0);
        CompositionRunExecutor.EstimatePackageTokens(CompositionLanguage.Greek, two).ShouldBeGreaterThan(CompositionRunExecutor.EstimatePackageTokens(CompositionLanguage.Greek, [one]));
        CompositionRunExecutor.EstimateOutputTokens(10).ShouldBe(600);
    }

    [Fact]
    public void Describe_ListsTheAnswerPartsInOrder()
    {
        var row = new CompositionAnswerRow(
            "G0094",
            "links",
            "high",
            [new CompositionAnswerPart("stem", "G1342", null, 2, false), new CompositionAnswerPart("prefix", null, "ἀ-", 1, true)],
            null);

        CompositionRunExecutor.Describe(row).ShouldBe("links: prefix ἀ- (hedged) + stem G1342");
        CompositionRunExecutor.Describe(new CompositionAnswerRow("G0094", "unknown", "low", [], null)).ShouldBe("unknown");
    }
}
