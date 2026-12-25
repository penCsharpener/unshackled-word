using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.Speakers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>The committed speaker files of <c>assets/seed/speakers</c> (roadmap 0041.2).</summary>
public class SpeakerSeedFileTests
{
    /// <summary>Ranks 0 to 49 as first committed: a changed rank recolours the whole Bible (07-risks).</summary>
    private static readonly string[] First50 =
    [
        "god", "moses", "david", "job", "solomon",
        "jeremiah", "paul", "joshua", "jacob", "peter",
        "daniel", "elihu-son-of-barakel", "isaiah", "samuel", "joseph",
        "man-in-linen-above-river", "saul", "eliphaz-the-temanite", "rabshakeh", "levites",
        "stephen", "elisha", "elijah", "israelites", "hezekiah-king-of-judah",
        "abraham", "balaam", "jonathan", "joab", "judah",
        "nehemiah", "john-the-baptist", "gabriel", "ahab-king-of-israel", "deborah",
        "abrahams-chief-servant", "ahijah-the-prophet", "nebuchadnezzar-king-of-babylon", "nathan", "zophar-the-naamathite",
        "artaxerxes-king-of-persia", "wisdom", "disciples", "bildad-the-shuhite", "pharaoh-3rd",
        "psalmist", "angel-who-talked-with-zechariah", "laban", "jehoshaphat-king-of-judah", "dan",
    ];

    private static byte[] ReadSeed(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "UnshackledWord.slnx")))
        {
            dir = dir.Parent;
        }

        dir.ShouldNotBeNull();

        return File.ReadAllBytes(Path.Combine(dir.FullName, "assets", "seed", relativePath));
    }

    private static List<SpeakerSeedLine> Speakers() => SpeakerSeed.ParseSpeakers(ReadSeed(SeedLayout.SpeakersPath));

    private static List<SpeakerSourceNameSeedLine> SourceNames() => SpeakerSeed.ParseSourceNames(ReadSeed(SeedLayout.SpeakerSourceNamesPath));

    [Fact]
    public void Every_source_name_leads_to_exactly_one_existing_speaker()
    {
        var keys = Speakers().Select(s => s.Key).ToHashSet();
        var names = SourceNames();

        names.Select(n => n.SourceName).Distinct(StringComparer.Ordinal).Count().ShouldBe(names.Count);
        names.Where(n => !keys.Contains(n.Key)).ShouldBeEmpty();
        keys.Except(names.Select(n => n.Key)).ShouldBeEmpty();
        names.ShouldAllBe(n => n.SourceName.Length <= 150 && !n.SourceName.Contains('/') && !n.SourceName.StartsWith("narrator-") && n.SourceName != "Needs Review");
    }

    [Fact]
    public void Keys_and_ranks_are_unique_and_only_Jesus_has_no_rank()
    {
        var speakers = Speakers();

        speakers.Select(s => s.Key).Distinct(StringComparer.Ordinal).Count().ShouldBe(speakers.Count);
        speakers.Where(s => s.ColorRank is null).Select(s => s.Key).ShouldBe(["jesus"]);
        speakers.Where(s => s.ColorRank is not null).Select(s => s.ColorRank!.Value).Order().ShouldBe(Enumerable.Range(0, speakers.Count - 1));
        speakers.ShouldAllBe(s => s.Key.Length <= 80 && s.NameDe.Length > 0 && s.NameDe.Length <= 120 && s.NameEn.Length > 0 && s.NameEn.Length <= 120);
    }

    [Fact]
    public void The_first_50_ranks_stay_as_stored() =>
        Speakers().Where(s => s.ColorRank < 50).OrderBy(s => s.ColorRank).Select(s => s.Key).ShouldBe(First50);
}
