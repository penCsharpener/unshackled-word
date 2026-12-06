using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Seeding.Derived;

/// <summary>
/// Turns a <see cref="StrongsCompositionRunResult"/> into the job report of <c>POST api/maintainer/composition/parse</c> (roadmap 0034.14): counts of the diff to the stored
/// <c>text-parse</c> rows, the builder counts per kind, outcome, origin and skip reason, and capped key lists. Pure.
/// </summary>
public static class StrongsCompositionStepReport
{
    public const string Kind = "composition";
    public const string ParseAction = "parse";
    public const string PreviewAction = "parsePreview";

    public static SeedStepReport From(StrongsCompositionRunResult result)
    {
        var diff = result.Diff;
        var report = new SeedStepReport { Kind = Kind, Action = result.DryRun ? PreviewAction : ParseAction }
            .WithCount("lexiconEntries", result.LexiconEntries)
            .WithCount("dictionaryEntries", result.DictionaryEntries)
            .WithCount("builderChecks", result.BuilderChecks)
            .WithCount("builderLinks", result.BuilderLinks)
            .WithCount("added", diff.Added.Count)
            .WithCount("changed", diff.Changed.Count)
            .WithCount("removed", diff.Removed.Count)
            .WithCount("unchanged", diff.Unchanged)
            .WithCount("protected", diff.ProtectedKeys.Count)
            .WithCount("pairsAdded", diff.PairsToInsert.Count)
            .WithCount("pairsRemoved", diff.PairsToDelete.Count)
            .WithCount("pairsPresent", diff.PairsAlreadyPresent)
            .WithCount("pairsUnmapped", diff.PairsUnmapped)
            .WithCount("disagreements", result.Report.Disagreements.Count);

        AddCounts(report, "kind:", result.Report.LinksByKind);
        AddCounts(report, "outcome:", result.Report.ChecksByOutcome);
        AddCounts(report, "origin:", result.Report.KeysByOrigin);
        AddCounts(report, "skip:", result.Report.SkippedByReason);

        return report
            .AddList("added", diff.Added, key => key)
            .AddList("changed", diff.Changed, key => key)
            .AddList("removed", diff.Removed, key => key)
            .AddList("protected", diff.ProtectedKeys, key => key)
            .AddList("disagreements", result.Report.Disagreements, d => $"{d.Key}: {d.DictionaryComponents} | {d.AbbottSmithComponents}")
            .AddList("skippedExamples", result.SkippedExamples(), s => $"{s.Key} [{s.Origin}] {s.Reason}: {s.Detail}");
    }

    private static void AddCounts(SeedStepReport report, string prefix, IReadOnlyDictionary<string, int> counts)
    {
        foreach (var (name, value) in counts.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            report.WithCount(prefix + name, value);
        }
    }
}
