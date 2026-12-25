using CsvHelper.Configuration;

namespace UnshackledWord.Infrastructure.Seed.Speakers;

/// <summary>One line of <c>speakers/speakers.csv</c>. <see cref="ColorRank"/> is empty for Jesus only.</summary>
public sealed class SpeakerSeedLine
{
    public string Key { get; set; } = string.Empty;
    public string NameDe { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public int? ColorRank { get; set; }
}

public sealed class SpeakerSeedLineMap : ClassMap<SpeakerSeedLine>
{
    public SpeakerSeedLineMap()
    {
        Map(x => x.Key).Index(0).Name("Key");
        Map(x => x.NameDe).Index(1).Name("NameDe");
        Map(x => x.NameEn).Index(2).Name("NameEn");
        Map(x => x.ColorRank).Index(3).Name("ColorRank");
    }
}

/// <summary>One line of <c>speakers/source-names.csv</c>: a name of the downloaded data and the key of the speaker it means.</summary>
public sealed class SpeakerSourceNameSeedLine
{
    public string SourceName { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
}

public sealed class SpeakerSourceNameSeedLineMap : ClassMap<SpeakerSourceNameSeedLine>
{
    public SpeakerSourceNameSeedLineMap()
    {
        Map(x => x.SourceName).Index(0).Name("SourceName");
        Map(x => x.Key).Index(1).Name("Key");
    }
}
