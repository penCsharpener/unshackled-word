using System.Text;
using UnshackledWord.Infrastructure.Seed.StrongsGerman;
using static UnshackledWord.Infrastructure.Seed.StrongsGerman.StrongsGermanSeed;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0036 without a database: format of <c>strongs-german/texts.csv</c>, validation of the lines and the per-text import decision.</summary>
public class StrongsGermanSeedFileTests
{
    private static StrongsGermanSeedLine Line(string key = "H1254A", string kind = "lexicon", string status = "approved", string source = "ai", string text = "erschaffen",
        string? hash = null) =>
        new() { Key = key, Kind = kind, Status = status, Source = source, SourceHash = hash, Text = text };

    private static TextState Ai(string text = "erschaffen") => new(text, "ai", null);
    private static TextState Human(string text = "erschaffen") => new(text, "human", null);

    [Fact]
    public void File_HasAHeaderLfLineEndings_QuotesMultiLineText_AndRoundTrips()
    {
        var hash = new string('a', 64);
        StrongsGermanSeedLine[] lines = [Line(text: "1) erschaffen\n1a) (Qal) \"formen\"", hash: hash), Line("H1254", "derivation", "proposed", "human", "eine Grundwurzel;")];

        var (bytes, sha) = Serialize(lines);

        Encoding.UTF8.GetString(bytes).ShouldBe("Key,Kind,Status,Source,SourceHash,Text\n"
            + $"H1254A,lexicon,approved,ai,{hash},\"1) erschaffen\n1a) (Qal) \"\"formen\"\"\"\n"
            + "H1254,derivation,proposed,human,,eine Grundwurzel;\n");
        sha.Length.ShouldBe(64);

        var parsed = Parse(bytes);
        parsed.Select(l => (l.Key, l.Kind, l.Status, l.Source, l.Text)).ShouldBe(lines.Select(l => (l.Key, l.Kind, l.Status, l.Source, l.Text)));
        parsed[0].SourceHash.ShouldBe(hash);
    }

    [Fact]
    public void File_WithoutStatusColumn_ReadsAsApproved()
    {
        var parsed = Parse(Encoding.UTF8.GetBytes("Key,Kind,Source,SourceHash,Text\nG1521,strongsDef,human,,hineinführen\n"));

        parsed.Single().Status.ShouldBe("approved");
    }

    [Fact]
    public void Validate_DropsInvalidLines_AndBothLinesOfADuplicate()
    {
        var (valid, problems) = Validate([
            Line(),
            Line("H1254A", "derivation"), // dictionary kinds take the base number only
            Line(kind: "gloss"),
            Line(status: "confirmed"),
            Line(source: "vocab"),
            Line(hash: "XYZ"),
            Line(text: "  "),
            Line("G1521", "kjvDef"),
            Line("G1521", "kjvDef", text: "anders"),
            Line("G1521", "strongsDef", hash: ""),
        ]);

        valid.Select(l => (l.Key, l.Kind)).ShouldBe([("H1254A", "lexicon"), ("G1521", "strongsDef")]);
        valid[1].SourceHash.ShouldBeNull();
        problems.Count.ShouldBe(7);
        problems.ShouldContain("G1521 kjvDef approved: duplicate line");
    }

    [Fact]
    public void Plan_ApprovedSeedText_InsertsReplacesOrKeepsByRank()
    {
        Plan(null, null, Ai(), null).ShouldBe(new TextPlan(ApprovedDecision.Insert, null, false));
        Plan(Ai(), null, Ai(), null).Approved.ShouldBe(ApprovedDecision.Unchanged);
        Plan(Ai("alt"), null, Ai(), null).Approved.ShouldBe(ApprovedDecision.Replace);
        Plan(Ai("alt"), null, Human(), null).Approved.ShouldBe(ApprovedDecision.Replace);
        Plan(Human("alt"), null, Human(), null).Approved.ShouldBe(ApprovedDecision.Replace);
        Plan(Human("alt"), null, Ai(), null).Approved.ShouldBe(ApprovedDecision.KeepHuman);
    }

    [Fact]
    public void Plan_AWrittenApprovedText_DiscardsTheLocalProposal()
    {
        Plan(null, Ai("vorschlag"), Ai(), null).DiscardLocalProposal.ShouldBeTrue();
        Plan(Ai(), Ai("vorschlag"), Ai(), null).DiscardLocalProposal.ShouldBeFalse();
        Plan(Human("alt"), Ai("vorschlag"), Ai(), null).DiscardLocalProposal.ShouldBeFalse();
    }

    [Fact]
    public void Plan_AProposalNeverTouchesAnApprovedText()
    {
        Plan(Human(), null, null, Ai("vorschlag")).ShouldBe(new TextPlan(null, ProposalDecision.SkipApprovedExists, false));
        Plan(null, null, Ai(), Ai("vorschlag")).Proposal.ShouldBe(ProposalDecision.SkipApprovedExists);
        Plan(null, null, null, Ai("vorschlag")).Proposal.ShouldBe(ProposalDecision.Insert);
        Plan(null, Ai("vorschlag"), null, Ai("vorschlag")).Proposal.ShouldBe(ProposalDecision.Unchanged);
        Plan(null, Ai("lokal"), null, Ai("vorschlag")).Proposal.ShouldBe(ProposalDecision.KeepLocalProposal);
    }
}
