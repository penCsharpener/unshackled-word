using CsvHelper.Configuration;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Infrastructure.Seed.ColorLayers;

/// <summary>One line of <c>color-layers/layers.csv</c>. Neither creator nor times: only name and description are text of the creator.</summary>
public sealed class ColorLayerSeedLine
{
    public string SeedKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public sealed class ColorLayerSeedLineMap : ClassMap<ColorLayerSeedLine>
{
    public ColorLayerSeedLineMap()
    {
        Map(x => x.SeedKey).Index(0).Name("SeedKey");
        Map(x => x.Name).Index(1).Name("Name");
        Map(x => x.Description).Index(2).Name("Description");
    }
}

/// <summary>One line of <c>color-layers/styles.csv</c>. <see cref="Style"/> is the place in the legend, 1 for the first; an empty colour = no such mark.</summary>
public sealed class ColorStyleSeedLine : ColorMarks
{
    public string Layer { get; set; } = string.Empty;
    public int Style { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class ColorStyleSeedLineMap : ClassMap<ColorStyleSeedLine>
{
    public ColorStyleSeedLineMap()
    {
        Map(x => x.Layer).Index(0).Name("Layer");
        Map(x => x.Style).Index(1).Name("Style");
        Map(x => x.Name).Index(2).Name("Name");
        Map(x => x.Background).Index(3).Name("Background");
        Map(x => x.Brackets).Index(4).Name("Brackets");
        Map(x => x.Quotes).Index(5).Name("Quotes");
        Map(x => x.QuotesDouble).Index(6).Name("QuotesDouble");
        Map(x => x.Underline).Index(7).Name("Underline");
        Map(x => x.DottedUnderline).Index(8).Name("DottedUnderline");
        Map(x => x.Box).Index(9).Name("Box");
        Map(x => x.Circle).Index(10).Name("Circle");
        Map(x => x.MarginLine).Index(11).Name("MarginLine");
        Map(x => x.Bold).Index(12).Name("Bold");
        Map(x => x.Italic).Index(13).Name("Italic");
    }
}

/// <summary>
/// One line of <c>color-layers/spans.csv</c>: a reader tag, in the order of creation within its chapter. <see cref="Words"/> are the source words
/// (<c>LxxRefId.Position.Occurrence.WordHash</c>), <see cref="German"/> the corrections (<c>+</c> or <c>-</c> and <c>HebRefId.Position.WordHash</c>).
/// </summary>
public sealed class ColorSpanSeedLine
{
    public string Layer { get; set; } = string.Empty;
    public int Style { get; set; }
    public int Book { get; set; }
    public int Chapter { get; set; }
    public string Words { get; set; } = string.Empty;
    public string German { get; set; } = string.Empty;
}

public sealed class ColorSpanSeedLineMap : ClassMap<ColorSpanSeedLine>
{
    public ColorSpanSeedLineMap()
    {
        Map(x => x.Layer).Index(0).Name("Layer");
        Map(x => x.Style).Index(1).Name("Style");
        Map(x => x.Book).Index(2).Name("Book");
        Map(x => x.Chapter).Index(3).Name("Chapter");
        Map(x => x.Words).Index(4).Name("Words");
        Map(x => x.German).Index(5).Name("German");
    }
}

/// <summary>One line of <c>color-layers/bulk-tags.csv</c>: a rule; the lines of a layer are in the order of the rules. All lists are separated by spaces.</summary>
public sealed class ColorBulkTagSeedLine
{
    public string Layer { get; set; } = string.Empty;
    public int Style { get; set; }
    public string Classes { get; set; } = string.Empty;
    public string Keys { get; set; } = string.Empty;
    public string ExcludedKeys { get; set; } = string.Empty;

    /// <summary>Occurrences left out, as <see cref="ColorSpanSeedLine.Words"/>.</summary>
    public string Exceptions { get; set; } = string.Empty;

    /// <summary>Seed keys of the word groups the rule names (roadmap 0045.5).</summary>
    public string Groups { get; set; } = string.Empty;
}

public sealed class ColorBulkTagSeedLineMap : ClassMap<ColorBulkTagSeedLine>
{
    public ColorBulkTagSeedLineMap()
    {
        Map(x => x.Layer).Index(0).Name("Layer");
        Map(x => x.Style).Index(1).Name("Style");
        Map(x => x.Classes).Index(2).Name("Classes");
        Map(x => x.Keys).Index(3).Name("Keys");
        Map(x => x.ExcludedKeys).Index(4).Name("ExcludedKeys");
        Map(x => x.Exceptions).Index(5).Name("Exceptions");
        // files written before the word groups have no such column
        Map(x => x.Groups).Index(6).Name("Groups").Optional();
    }
}

/// <summary>One line of <c>color-layers/groups.csv</c>: a word group; the numbers are separated by spaces. Neither creator nor times.</summary>
public sealed class ColorGroupSeedLine
{
    public string SeedKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Keys { get; set; } = string.Empty;
}

public sealed class ColorGroupSeedLineMap : ClassMap<ColorGroupSeedLine>
{
    public ColorGroupSeedLineMap()
    {
        Map(x => x.SeedKey).Index(0).Name("SeedKey");
        Map(x => x.Name).Index(1).Name("Name");
        Map(x => x.Description).Index(2).Name("Description");
        Map(x => x.Keys).Index(3).Name("Keys");
    }
}
