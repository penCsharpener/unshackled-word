using System.Text;
using UnshackledWord.Infrastructure.Seed.Composition;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0034.4 without a database: format of <c>composition/checks.csv</c> and <c>links.csv</c>, validation of the lines and the per-key import decision.</summary>
public class CompositionSeedFileTests
{
    private const string C = "confirmed";
    private const string P = "proposed";

    private static CompositionCheckSeedLine Check(string key, string outcome = "links", string source = "text-parse", string status = C) =>
        new() { Key = key, Status = status, Outcome = outcome, Source = source };

    private static CompositionLinkSeedLine Link(string key, int position, string kind = "stem", string? componentKey = "G0071", string? componentForm = null, int hedged = 0, string source = "text-parse",
        string status = C) =>
        new() { Key = key, Status = status, Position = position, Kind = kind, ComponentKey = componentKey, ComponentForm = componentForm, Hedged = hedged, Source = source };

    private static CompositionSeed.KeySet Set(string key, CompositionCheckSeedLine? check, params CompositionLinkSeedLine[] links) => new(key, check?.Status ?? links.FirstOrDefault()?.Status ?? C, check, links);

    private static CompositionSeed.KeySet ProposedSet(string key, string componentKey = "G0071", string source = "ai") =>
        new(key, P, Check(key, source: source, status: P), [Link(key, 1, componentKey: componentKey, source: source, status: P)]);

    private static CompositionSeed.KeySet ConfirmedSet(string key, string componentKey = "G0071", string source = "human") =>
        new(key, C, Check(key, source: source), [Link(key, 1, componentKey: componentKey, source: source)]);

    [Fact]
    public void Checks_HaveAHeaderLfLineEndingsAndRoundTrip()
    {
        CompositionCheckSeedLine[] checks = [Check("G1074"), Check("G1519", "primitive"), Check("G1519", "links", "ai", P), Check("H0001", "unknown", "ai")];
        var (bytes, hash) = CompositionSeed.SerializeChecks(checks);

        Encoding.UTF8.GetString(bytes).ShouldBe("Key,Status,Outcome,Source\nG1074,confirmed,links,text-parse\nG1519,confirmed,primitive,text-parse\nG1519,proposed,links,ai\nH0001,confirmed,unknown,ai\n");
        hash.Length.ShouldBe(64);
        CompositionSeed.ParseChecks(bytes).Select(l => (l.Key, l.Status, l.Outcome, l.Source)).ShouldBe(checks.Select(l => (l.Key, l.Status, l.Outcome, l.Source)));
        CompositionSeed.SerializeChecks(checks).Sha256.ShouldBe(hash);
    }

    [Fact]
    public void Links_HaveAHeaderEmptyComponentsAndRoundTrip()
    {
        CompositionLinkSeedLine[] links = [Link("G1521", 1, "prefix", "G1519"), Link("G0094", 1, "prefix", null, "ἀ-"), Link("G0094", 2, "stem", "G1342", null, 1, "ai", P)];
        var (bytes, _) = CompositionSeed.SerializeLinks(links);
        var text = Encoding.UTF8.GetString(bytes);

        text.ShouldBe("Key,Status,Position,Kind,ComponentKey,ComponentForm,Hedged,Source\nG1521,confirmed,1,prefix,G1519,,0,text-parse\nG0094,confirmed,1,prefix,,ἀ-,0,text-parse\nG0094,proposed,2,stem,G1342,,1,ai\n");
        var back = CompositionSeed.ParseLinks(bytes);
        back.Select(l => (l.Key, l.Status, l.Position, l.Kind, l.ComponentKey ?? "", l.ComponentForm ?? "", l.Hedged, l.Source))
            .ShouldBe(links.Select(l => (l.Key, l.Status, l.Position, l.Kind, l.ComponentKey ?? "", l.ComponentForm ?? "", l.Hedged, l.Source)));
    }

    [Fact]
    public void EmptyFiles_AreJustTheHeader_AndTheCommittedFilesParseToNothing()
    {
        Encoding.UTF8.GetString(CompositionSeed.SerializeChecks([]).Bytes).ShouldBe("Key,Status,Outcome,Source\n");
        Encoding.UTF8.GetString(CompositionSeed.SerializeLinks([]).Bytes).ShouldBe("Key,Status,Position,Kind,ComponentKey,ComponentForm,Hedged,Source\n");
        CompositionSeed.ParseChecks(Encoding.UTF8.GetBytes("Key,Status,Outcome,Source\n")).ShouldBeEmpty();
        CompositionSeed.ParseLinks(Encoding.UTF8.GetBytes("Key,Status,Position,Kind,ComponentKey,ComponentForm,Hedged,Source\r\n")).ShouldBeEmpty();
        CompositionSeed.ParseChecks(Encoding.UTF8.GetBytes("Key,Outcome,Source\n")).ShouldBeEmpty();
    }

    [Fact]
    public void FilesWithoutAStatusColumn_AreConfirmed()
    {
        CompositionSeed.ParseChecks(Encoding.UTF8.GetBytes("Key,Outcome,Source\nG1074,links,human\n")).Single().ShouldSatisfyAllConditions(l => l.Status.ShouldBe(C), l => l.Outcome.ShouldBe("links"));
        CompositionSeed.ParseLinks(Encoding.UTF8.GetBytes("Key,Position,Kind,ComponentKey,ComponentForm,Hedged,Source\nG1074,1,stem,G0071,,0,human\n")).Single()
            .ShouldSatisfyAllConditions(l => l.Status.ShouldBe(C), l => l.Position.ShouldBe(1), l => l.Source.ShouldBe("human"));
    }

    [Fact]
    public void BuildSets_SplitsAKeyIntoAConfirmedAndAProposedSet_AndRejectsAnUnknownStatus()
    {
        var (sets, problems) = CompositionSeed.BuildSets(
            [Check("G1000", status: P), Check("G1000"), Check("G2000", status: "maybe")],
            [Link("G1000", 1, status: P), Link("G1000", 1), Link("G1000", 2)]);

        problems.Count.ShouldBe(1);
        problems[0].ShouldStartWith("G2000");
        sets.Select(s => (s.Key, s.Status, s.Links.Count)).ShouldBe([("G1000", C, 2), ("G1000", P, 1)]);
    }

    [Fact]
    public void ParsingAcceptsCrLf()
    {
        var lines = CompositionSeed.ParseChecks(Encoding.UTF8.GetBytes("Key,Outcome,Source\r\nG1074,links,human\r\n"));

        lines.Single().ShouldSatisfyAllConditions(l => l.Key.ShouldBe("G1074"), l => l.Source.ShouldBe("human"));
    }

    [Fact]
    public void BuildSets_GroupsByKeyInOrdinalOrderAndSortsLinksByPosition()
    {
        var (sets, problems) = CompositionSeed.BuildSets(
            [Check("H0001", "unknown"), Check("G1521")],
            [Link("G1521", 2), Link("G1521", 1, "prefix", "G1519"), Link("G0094", 1)]);

        problems.ShouldBeEmpty();
        sets.Select(s => s.Key).ShouldBe(["G0094", "G1521", "H0001"]);
        sets[0].Check.ShouldBeNull();
        sets[1].Links.Select(l => l.Position).ShouldBe([1, 2]);
        sets[2].Links.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("g1074", "links", "ai")]
    [InlineData("G26", "links", "ai")]
    [InlineData("G1074", "maybe", "ai")]
    [InlineData("G1074", "links", "robot")]
    public void BuildSets_DropsAKeyWithAnInvalidCheck(string key, string outcome, string source)
    {
        var (sets, problems) = CompositionSeed.BuildSets([Check(key, outcome, source)], []);

        sets.ShouldBeEmpty();
        problems.Count.ShouldBe(1);
        problems[0].ShouldStartWith(key);
    }

    [Fact]
    public void BuildSets_DropsTheWholeKeyOfAnInvalidOrDuplicateLine_AndKeepsTheOthers()
    {
        var (sets, problems) = CompositionSeed.BuildSets(
            [Check("G1000"), Check("G1001"), Check("G1001")],
            [
                Link("G1000", 1), Link("G1000", 2, "nonsense"),
                Link("G2000", 1), Link("G2000", 1),
                Link("G3000", 0),
                Link("G4000", 1, componentKey: null, componentForm: null),
                Link("G5000", 1, componentKey: "G5000"),
                Link("G6000", 1, componentKey: "x1"),
                Link("G7000", 1, hedged: 2),
                Link("G8000", 1, componentKey: null, componentForm: "ἀ-"),
            ]);

        sets.Select(s => s.Key).ShouldBe(["G8000"]);
        problems.Select(p => p[..5]).ShouldBe(["G1000", "G1001", "G2000", "G3000", "G4000", "G5000", "G6000", "G7000"]);
    }

    [Fact]
    public void Decide_InsertsWhenNothingIsLocal()
    {
        var seed = Set("G1", Check("G1074"), Link("G1074", 1));

        CompositionSeed.Decide(null, seed).ShouldBe(CompositionSeed.Decision.Insert);
        CompositionSeed.Decide(Set("G1074", null), seed).ShouldBe(CompositionSeed.Decision.Insert);
    }

    [Fact]
    public void Decide_SkipsEqualSets_NullAndEmptyComponentsBeingEqual()
    {
        var local = Set("G1074", Check("G1074"), Link("G1074", 1, componentKey: null, componentForm: "ἀ-"));
        var seed = Set("G1074", Check("G1074"), Link("G1074", 1, componentKey: "", componentForm: "ἀ-"));

        CompositionSeed.Decide(local, seed).ShouldBe(CompositionSeed.Decision.Unchanged);
    }

    [Theory]
    [InlineData("human", "human", "Replace")]
    [InlineData("human", "ai", "KeepHuman")]
    [InlineData("human", "vocab", "KeepHuman")]
    [InlineData("human", "text-parse", "KeepHuman")]
    [InlineData("ai", "human", "Replace")]
    [InlineData("ai", "ai", "Replace")]
    [InlineData("ai", "vocab", "KeepHigher")]
    [InlineData("ai", "text-parse", "KeepHigher")]
    [InlineData("vocab", "human", "Replace")]
    [InlineData("vocab", "ai", "Replace")]
    [InlineData("vocab", "vocab", "Replace")]
    [InlineData("vocab", "text-parse", "KeepHigher")]
    [InlineData("text-parse", "human", "Replace")]
    [InlineData("text-parse", "ai", "Replace")]
    [InlineData("text-parse", "vocab", "Replace")]
    [InlineData("text-parse", "text-parse", "Replace")]
    public void Decide_ReplacesADifferingSetOnlyWhenTheSeedSourceRanksEqualOrHigher(string localSource, string seedSource, string expected)
    {
        var local = Set("G1074", Check("G1074", source: localSource), Link("G1074", 1, "root", "G0001", source: localSource));
        var seed = Set("G1074", Check("G1074", source: seedSource), Link("G1074", 1, "stem", "G0002", source: seedSource));

        CompositionSeed.Decide(local, seed).ToString().ShouldBe(expected);
    }

    [Fact]
    public void Decide_EqualSetsStayUnchangedWhateverTheSources()
    {
        var local = Set("G1074", Check("G1074", source: "human"), Link("G1074", 1, source: "human"));

        CompositionSeed.Decide(local, Set("G1074", Check("G1074", source: "human"), Link("G1074", 1, source: "human"))).ShouldBe(CompositionSeed.Decision.Unchanged);
    }

    [Fact]
    public void Decide_AHumanLinkInAnOtherwiseAiSetCountsAsHuman()
    {
        var local = Set("G1074", Check("G1074", source: "ai"), Link("G1074", 1, source: "human"));

        local.IsHuman.ShouldBeTrue();
        CompositionSeed.Decide(local, Set("G1074", Check("G1074", "primitive"))).ShouldBe(CompositionSeed.Decision.KeepHuman);
    }

    // ---- decision table: local (none / confirmed / proposal / both) x seed (confirmed / proposed / both) -----------------------------

    private static CompositionSeed.KeySet? Local(string state, string kind) => kind switch
    {
        "confirmed" => state is "confirmed" or "both" ? ConfirmedSet("G1074", "G0001", "ai") : null,
        _ => state is "proposal" or "both" ? ProposedSet("G1074", "G0001") : null,
    };

    [Theory]
    // seed confirmed only (rank: local ai vs seed human => replace)
    [InlineData("none", "confirmed", "Insert", "", false)]
    [InlineData("confirmed", "confirmed", "Replace", "", false)]
    [InlineData("proposal", "confirmed", "Insert", "", true)]
    [InlineData("both", "confirmed", "Replace", "", true)]
    // seed proposed only
    [InlineData("none", "proposed", "", "Insert", false)]
    [InlineData("confirmed", "proposed", "", "SkipConfirmedExists", false)]
    [InlineData("proposal", "proposed", "", "KeepLocalProposal", false)]
    [InlineData("both", "proposed", "", "SkipConfirmedExists", false)]
    // seed has both: a written confirmed set makes the proposal pointless
    [InlineData("none", "both", "Insert", "SkipConfirmedExists", false)]
    [InlineData("confirmed", "both", "Replace", "SkipConfirmedExists", false)]
    [InlineData("proposal", "both", "Insert", "SkipConfirmedExists", true)]
    [InlineData("both", "both", "Replace", "SkipConfirmedExists", true)]
    public void Plan_CoversEveryCombinationOfLocalAndSeedState(string local, string seed, string confirmed, string proposal, bool discard)
    {
        var plan = CompositionSeed.Plan(Local(local, "confirmed"), Local(local, "proposal"),
            seed is "confirmed" or "both" ? ConfirmedSet("G1074", "G0002") : null,
            seed is "proposed" or "both" ? ProposedSet("G1074", "G0002") : null);

        (plan.Confirmed?.ToString() ?? "").ShouldBe(confirmed);
        (plan.Proposal?.ToString() ?? "").ShouldBe(proposal);
        plan.DiscardLocalProposal.ShouldBe(discard);
    }

    [Fact]
    public void Plan_AProposalNeverReplacesAConfirmedSet_EvenOfALowerRank()
    {
        var plan = CompositionSeed.Plan(ConfirmedSet("G1074", source: "text-parse"), null, null, ProposedSet("G1074", "G0002"));

        plan.Confirmed.ShouldBeNull();
        plan.Proposal.ShouldBe(CompositionSeed.ProposalDecision.SkipConfirmedExists);
        plan.DiscardLocalProposal.ShouldBeFalse();
    }

    [Fact]
    public void Plan_EqualProposalsAreUnchanged_AndADifferingLocalOneIsKept()
    {
        CompositionSeed.Plan(null, ProposedSet("G1074"), null, ProposedSet("G1074")).Proposal.ShouldBe(CompositionSeed.ProposalDecision.Unchanged);
        CompositionSeed.Plan(null, ProposedSet("G1074"), null, ProposedSet("G1074", "G0002")).Proposal.ShouldBe(CompositionSeed.ProposalDecision.KeepLocalProposal);
    }

    [Theory]
    [InlineData("human", "ai", "KeepHuman")]
    [InlineData("ai", "text-parse", "KeepHigher")]
    [InlineData("vocab", "ai", "Replace")]
    public void Plan_TheConfirmedSetKeepsTheRankRule_AndAKeptSetKeepsTheLocalProposal(string localSource, string seedSource, string expected)
    {
        var plan = CompositionSeed.Plan(ConfirmedSet("G1074", "G0001", localSource), ProposedSet("G1074", "G0009"), ConfirmedSet("G1074", "G0002", seedSource), null);

        plan.Confirmed.ToString().ShouldBe(expected);
        plan.DiscardLocalProposal.ShouldBe(expected == "Replace");
    }

    [Fact]
    public void Plan_AnUnchangedConfirmedSetLeavesTheLocalProposalAlone()
    {
        var plan = CompositionSeed.Plan(ConfirmedSet("G1074"), ProposedSet("G1074", "G0009"), ConfirmedSet("G1074"), null);

        plan.Confirmed.ShouldBe(CompositionSeed.Decision.Unchanged);
        plan.DiscardLocalProposal.ShouldBeFalse();
    }
}
