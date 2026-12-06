using CsvHelper.Configuration;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;

namespace UnshackledWord.Infrastructure.Seed.StrongsGerman;

/// <summary>
/// One line of <c>assets/seed/strongs-german/texts.csv</c> (roadmap 0036): one approved or proposed <c>StrongsGermanTexts</c> row. Keyed by Strong's key, kind and
/// <see cref="Status"/>; the German text only (never the English source), user, run, model and dates are not exported.
/// </summary>
public sealed class StrongsGermanSeedLine
{
    public string Key { get; set; } = string.Empty;

    /// <summary><c>lexicon</c>, <c>derivation</c>, <c>strongsDef</c> or <c>kjvDef</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary><c>approved</c> or <c>proposed</c>; a file without the column counts as <c>approved</c>.</summary>
    public string Status { get; set; } = StrongsGermanText.Approved;

    /// <summary><c>ai</c> or <c>human</c>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>SHA-256 of the English value the text was translated from; empty when unknown.</summary>
    public string? SourceHash { get; set; }

    public string Text { get; set; } = string.Empty;
}

public sealed class StrongsGermanSeedLineMap : ClassMap<StrongsGermanSeedLine>
{
    public StrongsGermanSeedLineMap()
    {
        Map(x => x.Key).Index(0).Name("Key");
        Map(x => x.Kind).Index(1).Name("Kind");
        Map(x => x.Status).Index(2).Name("Status").Optional().Default(StrongsGermanText.Approved);
        Map(x => x.Source).Index(3).Name("Source");
        Map(x => x.SourceHash).Index(4).Name("SourceHash");
        Map(x => x.Text).Index(5).Name("Text");
    }
}
