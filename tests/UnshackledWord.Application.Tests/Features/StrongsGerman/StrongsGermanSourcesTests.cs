using System.Text.Json;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.StrongsGerman;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;

namespace UnshackledWord.Application.Tests.Features.StrongsGerman;

/// <summary>Roadmap 0036.2: which English texts are asked, the bulk plan and the package/answer format.</summary>
public class StrongsGermanSourcesTests
{
    private static readonly StrongsDictionaryEntry Dictionary = new("H1254", "בָּרָא", null, "a primitive root;", "to create; (qal) to shape", "choose, create (creator), cut down");

    [Fact]
    public void Build_AllKinds_TranslatesLexiconDerivationAndDefinition_NeverKjvDef()
    {
        var (sources, skipped) = StrongsGermanSources.Build("H1254A", "1) to create<br>1a) (Qal) to shape", Dictionary, null);

        sources.Select(s => (s.Key, s.Kind)).ShouldBe([("H1254A", "lexicon"), ("H1254", "derivation"), ("H1254", "strongsDef")]);
        sources[0].English.ShouldBe("1) to create\n1a) (Qal) to shape");
        sources[0].Raw.ShouldBe("1) to create<br>1a) (Qal) to shape");
        sources[0].SourceHash.ShouldBe(StrongsGermanText.HashSource("1) to create<br>1a) (Qal) to shape"));
        skipped.ShouldBeEmpty();
        StrongsGermanSources.IsTranslatable("kjvDef").ShouldBeFalse();
    }

    [Fact]
    public void Build_RequestedKindWithoutText_IsReportedAsSkipped_AnImplicitOneIsNot()
    {
        var empty = new StrongsDictionaryEntry("H1254", string.Empty, null, null, "to create", null);

        StrongsGermanSources.Build("H1254A", "x text", empty, null).Skipped.ShouldBeEmpty();

        var (sources, skipped) = StrongsGermanSources.Build("H1254A", null, empty, ["lexicon", "derivation", "strongsDef"]);

        sources.Select(s => s.Kind).ShouldBe(["strongsDef"]);
        skipped.Select(s => (s.Key, s.Kind)).ShouldBe([("H1254A", "lexicon"), ("H1254", "derivation")]);
    }

    [Fact]
    public void Build_ATextOverTheCap_IsSkippedNotCut()
    {
        var (sources, skipped) = StrongsGermanSources.Build("G0001", new string('a', 13_000), null, null);

        sources.ShouldBeEmpty();
        skipped.Single().Reason.ShouldContain("12000");
    }

    [Fact]
    public void Plan_SkipsPartsWithAGermanRow_AndGivesTheDictionaryToTheFirstVariant()
    {
        StrongsGermanCandidate Candidate(string key, bool hasLexicon = false, bool hasDerivation = false, bool hasDef = false) =>
            new(key, "lexicon " + key, "H1254", "a root;", "to create", hasLexicon, hasDerivation, hasDef, 100);

        var plans = StrongsGermanBatch.Plan([Candidate("H1254A"), Candidate("H1254B"), Candidate("H1254C", hasLexicon: true)]);

        plans.Select(p => p.Key).ShouldBe(["H1254A", "H1254B"]);
        plans[0].Sources.Select(s => s.Kind).ShouldBe(["lexicon", "derivation", "strongsDef"]);
        plans[1].Sources.Select(s => s.Kind).ShouldBe(["lexicon"]);
    }

    [Fact]
    public void Plan_OnlyAsksTheMissingDictionaryPart()
    {
        var plans = StrongsGermanBatch.Plan([new StrongsGermanCandidate("G0094", "unjust", "G0094", "from G1", "unjust", true, true, false, 5)]);

        plans.Single().Sources.Select(s => (s.Key, s.Kind)).ShouldBe([("G0094", "strongsDef")]);
    }

    // An entry whose lexicon text cleans to nothing and whose dictionary parts have rows: the SQL still selects it, the plan has nothing to ask.
    private static StrongsGermanCandidate Empty(string key) => new(key, "<br>", "H" + key[1..], null, null, false, true, true, 1000);

    private static StrongsGermanCandidate Work(string key) => new(key, "lexicon " + key, key, null, null, false, true, true, 10);

    [Fact]
    public async Task PlanPaged_PagesPastEntriesWithoutWork_UntilTheLimitHasTexts()
    {
        StrongsGermanBatch.Plan([Empty("H0001")]).ShouldBeEmpty();
        List<StrongsGermanCandidate> all = [Empty("H0001"), Empty("H0002"), Empty("H0003"), Work("G0001"), Work("G0002"), Work("G0003")];
        var offsets = new List<int>();

        var plans = await StrongsGermanBatch.PlanPagedAsync((offset, count, _) =>
        {
            offsets.Add(offset);
            return Task.FromResult<IReadOnlyList<StrongsGermanCandidate>>(all.Skip(offset).Take(count).ToList());
        }, limit: 2, pageSize: 2, TestContext.Current.CancellationToken);

        plans.Select(p => p.Key).ShouldBe(["G0001", "G0002"]);
        offsets.ShouldBe([0, 2, 4]);
    }

    [Fact]
    public async Task PlanPaged_StopsWhenTheCandidatesRunOut()
    {
        List<StrongsGermanCandidate> all = [Empty("H0001"), Work("G0001")];

        var plans = await StrongsGermanBatch.PlanPagedAsync((offset, count, _) =>
            Task.FromResult<IReadOnlyList<StrongsGermanCandidate>>(all.Skip(offset).Take(count).ToList()), limit: 5, pageSize: 2, TestContext.Current.CancellationToken);

        plans.Select(p => p.Key).ShouldBe(["G0001"]);
    }

    [Fact]
    public void Take_KeepsSkippedOnlyPlansBeforeTheLimit_AndCutsAfterIt()
    {
        StrongsGermanEntryPlan WithWork(string key) => new(key, [new StrongsGermanSource(key, "lexicon", "x", "x")], []);
        StrongsGermanEntryPlan SkipOnly(string key) => new(key, [], [new StrongsGermanSkip(key, "lexicon", "too long")]);

        StrongsGermanBatch.Take([SkipOnly("G1"), WithWork("G2"), SkipOnly("G3"), WithWork("G4"), SkipOnly("G5"), WithWork("G6")], 2)
            .Select(p => p.Key).ShouldBe(["G1", "G2", "G3", "G4"]);
    }

    [Fact]
    public void Package_RoundTrips_AndKeepsGreekReadable()
    {
        var source = new StrongsGermanSource("G0094", "strongsDef", "ἀδικία", "ἀδικία");
        var json = StrongsGermanPackage.Build("G0094", [(source, null), (source with { Kind = "derivation" }, "Strong's numbers differ")]);

        json.ShouldContain("ἀδικία");
        json.ShouldContain("\"problem\":\"Strong's numbers differ\"");
        json.Split("problem").Length.ShouldBe(2);

        StrongsGermanPackage.Parse("""{"texts":[{"kind":"lexicon","german":"a"},{"kind":"lexicon","german":"b"},{"kind":"x"},{"kind":"derivation","german":3}]}""")
            .ShouldBe(new Dictionary<string, string> { ["lexicon"] = "a" });
        Should.Throw<JsonException>(() => StrongsGermanPackage.Parse("""{"nope":[]}"""));
        Should.Throw<JsonException>(() => StrongsGermanPackage.Parse("not json"));
    }

    [Fact]
    public void OutputEstimate_GrowsWithTheText() =>
        StrongsGermanPackage.EstimateOutputTokens([new StrongsGermanSource("G1", "lexicon", "x", new string('a', 4000))])
            .ShouldBeGreaterThan(StrongsGermanPackage.EstimateOutputTokens([new StrongsGermanSource("G1", "lexicon", "x", "a")]));
}
