using CsvHelper.Configuration;

namespace UnshackledWord.Infrastructure.Seed.Composition;

/// <summary>
/// One line of <c>assets/seed/composition/checks.csv</c> (roadmap 0034.4, docs/roadmaps/0034-word-composition/04-seed.md): one confirmed
/// <c>StrongsCompositionChecks</c> row. Keyed by Strong's key (<c>G1074</c>, <c>H1254A</c>), no ids, no text; user, run, note and dates are not exported.
/// </summary>
public sealed class CompositionCheckSeedLine
{
    public string Key { get; set; } = string.Empty;

    /// <summary><c>links</c>, <c>primitive</c>, <c>foreign</c> or <c>unknown</c>.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary><c>text-parse</c>, <c>vocab</c>, <c>ai</c> or <c>human</c>.</summary>
    public string Source { get; set; } = string.Empty;
}

public sealed class CompositionCheckSeedLineMap : ClassMap<CompositionCheckSeedLine>
{
    public CompositionCheckSeedLineMap()
    {
        Map(x => x.Key).Index(0).Name("Key");
        Map(x => x.Outcome).Index(1).Name("Outcome");
        Map(x => x.Source).Index(2).Name("Source");
    }
}

/// <summary>
/// One line of <c>assets/seed/composition/links.csv</c>: one confirmed <c>StrongsCompositionLinks</c> row. <see cref="ComponentKey"/> and
/// <see cref="ComponentForm"/> are empty when null; <see cref="Hedged"/> is 0 or 1.
/// </summary>
public sealed class CompositionLinkSeedLine
{
    /// <summary>The word that is formed (table column <c>ParentKey</c>).</summary>
    public string Key { get; set; } = string.Empty;

    public int Position { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string? ComponentKey { get; set; }
    public string? ComponentForm { get; set; }
    public int Hedged { get; set; }
    public string Source { get; set; } = string.Empty;
}

public sealed class CompositionLinkSeedLineMap : ClassMap<CompositionLinkSeedLine>
{
    public CompositionLinkSeedLineMap()
    {
        Map(x => x.Key).Index(0).Name("Key");
        Map(x => x.Position).Index(1).Name("Position");
        Map(x => x.Kind).Index(2).Name("Kind");
        Map(x => x.ComponentKey).Index(3).Name("ComponentKey");
        Map(x => x.ComponentForm).Index(4).Name("ComponentForm");
        Map(x => x.Hedged).Index(5).Name("Hedged");
        Map(x => x.Source).Index(6).Name("Source");
    }
}
