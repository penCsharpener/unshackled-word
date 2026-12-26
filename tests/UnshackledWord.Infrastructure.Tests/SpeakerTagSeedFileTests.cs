using UnshackledWord.Infrastructure.Seed.Speakers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0041.9: format and checks of the files of the own speaker layer.</summary>
public class SpeakerTagSeedFileTests
{
    private static SpeakerTagSeedLine Tag(string status = "confirmed", string hash = "0123abcd") =>
        new() { LxxRefId = 43003016, Position = 1, WordHash = hash, Status = status, Speaker = "jesus", Source = "human" };

    private static SpeakerRunItemSeedLine Item(string kind = "speaker", string state = "pending", string speaker = "jesus",
        string words = "43003016.1.0.0123abcd") =>
        new() { BibleBookId = 43, Chapter = 3, Kind = kind, State = state, Speaker = speaker, Words = words, Reason = "a, \"b\"" };

    private static SpeakerTagSeedData Data(SpeakerTagSeedLine[]? tags = null, SpeakerRunItemSeedLine[]? items = null, SpeakerSeedLine[]? speakers = null) =>
        new(tags ?? [], items ?? [], speakers ?? []);

    [Fact]
    public void Files_survive_a_round_trip_byte_for_byte_with_LF()
    {
        var (tags, _) = SpeakerTagSeedFiles.Serialize([Tag(), new SpeakerTagSeedLine { LxxRefId = 1003001, Status = "proposed", WordHash = "00000000", Source = "ai" }]);
        var (items, _) = SpeakerTagSeedFiles.Serialize([Item()]);

        SpeakerTagSeedFiles.Serialize(SpeakerTagSeedFiles.ParseTags(tags)).Bytes.ShouldBe(tags);
        SpeakerTagSeedFiles.Serialize(SpeakerTagSeedFiles.ParseItems(items)).Bytes.ShouldBe(items);
        tags.ShouldNotContain((byte)'\r');
        SpeakerTagSeedFiles.ParseTags(tags)[1].Speaker.ShouldBe(string.Empty);
    }

    [Fact]
    public void Valid_lines_pass()
    {
        SpeakerTagSeedFiles.Validate(Data([Tag(), Tag("proposed")],
            [Item(), Item("unknown", "", ""), Item("narrator", "rejected", ""), Item("speaker", "changed", words: "43003017.1.0.0123abcd")],
            [new SpeakerSeedLine { Key = "a-b", NameDe = "A", NameEn = "B", ColorRank = 3 }]));
    }

    [Fact]
    public void Every_broken_line_is_named_before_anything_is_written()
    {
        var error = Should.Throw<InvalidDataException>(() => SpeakerTagSeedFiles.Validate(Data(
            [Tag(), Tag(), Tag("confirmed", "xyz"), Tag("other")],
            [Item(state: ""), Item("unknown", "pending", ""), Item(speaker: ""), Item(words: "1.2.3"), Item(), Item()],
            [new SpeakerSeedLine { Key = "Bad Key", NameDe = "A", NameEn = "B" }])));

        error.Message.ShouldContain("tags.csv line 4");
        error.Message.ShouldContain("tags.csv line 5");
        error.Message.ShouldContain("twice");
        error.Message.ShouldContain("run-items.csv line 2");
        error.Message.ShouldContain("another pending line");
        error.Message.ShouldContain("app-speakers.csv line 2");
    }

    [Fact]
    public void The_shipped_files_are_valid()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "UnshackledWord.slnx")))
        {
            folder = folder.Parent;
        }

        folder.ShouldNotBeNull();
        var seed = Path.Combine(folder.FullName, "assets", "seed", "speakers");
        SpeakerTagSeedFiles.Validate(new SpeakerTagSeedData(
            SpeakerTagSeedFiles.ParseTags(File.ReadAllBytes(Path.Combine(seed, "tags.csv"))),
            SpeakerTagSeedFiles.ParseItems(File.ReadAllBytes(Path.Combine(seed, "run-items.csv"))),
            SpeakerTagSeedFiles.ParseAppSpeakers(File.ReadAllBytes(Path.Combine(seed, "app-speakers.csv")))));
    }
}
