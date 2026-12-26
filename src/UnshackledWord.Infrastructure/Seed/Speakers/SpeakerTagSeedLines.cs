using CsvHelper.Configuration;

namespace UnshackledWord.Infrastructure.Seed.Speakers;

/// <summary>One line of <c>speakers/tags.csv</c>: one <c>SpeakerWordTags</c> row by its natural key. <see cref="Speaker"/> is the key, empty = the narrator.</summary>
public sealed class SpeakerTagSeedLine
{
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public short Occurrence { get; set; }
    public string WordHash { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Speaker { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
}

public sealed class SpeakerTagSeedLineMap : ClassMap<SpeakerTagSeedLine>
{
    public SpeakerTagSeedLineMap()
    {
        Map(x => x.LxxRefId).Index(0).Name("LxxRefId");
        Map(x => x.Position).Index(1).Name("Position");
        Map(x => x.Occurrence).Index(2).Name("Occurrence");
        Map(x => x.WordHash).Index(3).Name("WordHash");
        Map(x => x.Status).Index(4).Name("Status");
        Map(x => x.Speaker).Index(5).Name("Speaker");
        Map(x => x.Source).Index(6).Name("Source");
    }
}

/// <summary>
/// One line of <c>speakers/run-items.csv</c>: one <c>SpeakerRunItems</c> row without run, model, user and time. <see cref="Words"/> are the addresses of its
/// words (<c>LxxRefId.Position.Occurrence.WordHash</c>, separated by spaces); the speakers before and after are computed again from the importing database.
/// </summary>
public sealed class SpeakerRunItemSeedLine
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string Speaker { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Confidence { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string FinalSpeaker { get; set; } = string.Empty;
    public string Words { get; set; } = string.Empty;
}

public sealed class SpeakerRunItemSeedLineMap : ClassMap<SpeakerRunItemSeedLine>
{
    public SpeakerRunItemSeedLineMap()
    {
        Map(x => x.BibleBookId).Index(0).Name("BibleBookId");
        Map(x => x.Chapter).Index(1).Name("Chapter");
        Map(x => x.Kind).Index(2).Name("Kind");
        Map(x => x.Speaker).Index(3).Name("Speaker");
        Map(x => x.Name).Index(4).Name("Name");
        Map(x => x.Confidence).Index(5).Name("Confidence");
        Map(x => x.Reason).Index(6).Name("Reason");
        Map(x => x.State).Index(7).Name("State");
        Map(x => x.FinalSpeaker).Index(8).Name("FinalSpeaker");
        Map(x => x.Words).Index(9).Name("Words");
    }
}
