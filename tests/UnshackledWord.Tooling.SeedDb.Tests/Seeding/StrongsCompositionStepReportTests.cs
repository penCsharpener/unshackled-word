using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Seeding.Derived;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

/// <summary>Roadmap 0034.14: the job report of the text re-parse (counts of the diff, builder counts, capped key lists, preview vs real run).</summary>
public class StrongsCompositionStepReportTests
{
    private static StrongsCompositionRunResult Result(bool dryRun)
    {
        var diff = new StrongsCompositionDiff { Unchanged = 7 };
        diff.Added.AddRange(["G0001", "G0002"]);
        diff.Changed.Add("G0003");
        diff.Removed.Add("G0004");
        diff.ProtectedKeys.Add("G0005");
        diff.PairsToInsert.Add(new LanguagePairRow(1, 2));
        diff.PairsAlreadyPresent = 4;

        var report = new StrongsCompositionReport();
        report.LinksByKind["stem"] = 5;
        report.ChecksByOutcome["links"] = 3;
        report.KeysByOrigin["strongs-dict"] = 3;
        report.SkippedByReason["ambiguous"] = 2;
        report.Skipped.Add(new CompositionSkipped("G0009", "strongs-dict", "ambiguous", "G3624"));
        report.Disagreements.Add(new CompositionDisagreement("G0010", "G0001", "G0002"));

        return new StrongsCompositionRunResult(dryRun, diff, report, 22717, 14197, 5, 3);
    }

    [Fact]
    public void A_preview_is_marked_and_carries_the_diff_counts()
    {
        var step = StrongsCompositionStepReport.From(Result(true));

        step.Kind.ShouldBe("composition");
        step.Action.ShouldBe("parsePreview");
        step.Counts["added"].ShouldBe(2);
        step.Counts["changed"].ShouldBe(1);
        step.Counts["removed"].ShouldBe(1);
        step.Counts["unchanged"].ShouldBe(7);
        step.Counts["protected"].ShouldBe(1);
        step.Counts["pairsAdded"].ShouldBe(1);
        step.Counts["pairsPresent"].ShouldBe(4);
        step.Counts["lexiconEntries"].ShouldBe(22717);
    }

    [Fact]
    public void A_real_run_has_its_own_action()
    {
        StrongsCompositionStepReport.From(Result(false)).Action.ShouldBe("parse");
    }

    [Fact]
    public void Builder_counts_and_lists_are_reported()
    {
        var step = StrongsCompositionStepReport.From(Result(true));

        step.Counts["kind:stem"].ShouldBe(5);
        step.Counts["outcome:links"].ShouldBe(3);
        step.Counts["origin:strongs-dict"].ShouldBe(3);
        step.Counts["skip:ambiguous"].ShouldBe(2);
        step.Counts["disagreements"].ShouldBe(1);
        step.Lists["added"].Items.ShouldBe(["G0001", "G0002"]);
        step.Lists["protected"].Total.ShouldBe(1);
        step.Lists["skippedExamples"].Items.ShouldBe(["G0009 [strongs-dict] ambiguous: G3624"]);
        step.Lists["disagreements"].Items.ShouldBe(["G0010: G0001 | G0002"]);
    }

    [Fact]
    public void Key_lists_are_capped_but_keep_their_total()
    {
        var result = Result(true);
        result.Diff.Added.AddRange(Enumerable.Range(10, 400).Select(i => $"G{i:D4}"));

        var added = StrongsCompositionStepReport.From(result).Lists["added"];

        added.Total.ShouldBe(402);
        added.Items.Count.ShouldBe(SeedStepReport.MaxListItems);
    }
}
