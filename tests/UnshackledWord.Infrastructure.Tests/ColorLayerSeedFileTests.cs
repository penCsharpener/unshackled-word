using System.Text;
using UnshackledWord.Infrastructure.Seed.ColorLayers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Roadmap 0044.11: format and checks of the colour layer files.</summary>
public class ColorLayerSeedFileTests
{
    private const string Key = "0b8c1c0e-6a0f-4a43-9d1c-2f3a5e7b9c11";

    private static ColorLayerSeedData Data() => new(
        [new ColorLayerSeedLine { SeedKey = Key, Name = "Ebene", Description = "Zeile 1\nZeile 2, mit Komma" }],
        [
            new ColorStyleSeedLine { Layer = Key, Style = 1, Name = "Engel", Underline = "green" },
            new ColorStyleSeedLine { Layer = Key, Style = 2, Name = "Rede", Quotes = "blue", QuotesDouble = true, Bold = true },
        ],
        [new ColorSpanSeedLine { Layer = Key, Style = 2, Book = 1, Chapter = 1, Words = "1001001.1.0.0123abcd 1001001.2.0.0123abce", German = "+1001001.2.0123abcd -1001001.4.0123abcd" }],
        [new ColorBulkTagSeedLine { Layer = Key, Style = 1, Classes = "person", Keys = "H4397H", ExcludedKeys = "H4397G", Exceptions = "1016007.2.0.0123abcd" }]);

    private static ColorLayerSeedData Reread(ColorLayerSeedData data, Func<string, string>? change = null)
    {
        byte[] Bytes((byte[] Bytes, string Sha256) file) => change is null ? file.Bytes : Encoding.UTF8.GetBytes(change(Encoding.UTF8.GetString(file.Bytes)));

        return ColorLayerSeedFiles.Parse(Bytes(ColorLayerSeedFiles.Serialize(data.Layers)), Bytes(ColorLayerSeedFiles.Serialize(data.Styles)),
            Bytes(ColorLayerSeedFiles.Serialize(data.Spans)), Bytes(ColorLayerSeedFiles.Serialize(data.BulkTags)));
    }

    [Fact]
    public void The_files_have_these_columns_and_no_place_for_users_or_times()
    {
        static string Text((byte[] Bytes, string Sha256) file) => Encoding.UTF8.GetString(file.Bytes);

        Text(ColorLayerSeedFiles.Serialize(Array.Empty<ColorLayerSeedLine>())).ShouldBe("SeedKey,Name,Description\n");
        Text(ColorLayerSeedFiles.Serialize(Array.Empty<ColorStyleSeedLine>()))
            .ShouldBe("Layer,Style,Name,Background,Brackets,Quotes,QuotesDouble,Underline,DottedUnderline,Box,Circle,MarginLine,Bold,Italic\n");
        Text(ColorLayerSeedFiles.Serialize(Array.Empty<ColorSpanSeedLine>())).ShouldBe("Layer,Style,Book,Chapter,Words,German\n");
        Text(ColorLayerSeedFiles.Serialize(Array.Empty<ColorBulkTagSeedLine>())).ShouldBe("Layer,Style,Classes,Keys,ExcludedKeys,Exceptions,Groups\n");
        Text(ColorLayerSeedFiles.Serialize(Array.Empty<ColorGroupSeedLine>())).ShouldBe("SeedKey,Name,Description,Keys\n");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Written_files_are_read_back_unchanged_also_after_a_crlf_checkout(bool crlf)
    {
        var data = Data();

        var read = Reread(data, crlf ? text => text.Replace("\n", "\r\n") : null);

        ColorLayerSeedFiles.Validate(read);
        read.Layers.ToList().ShouldBeEquivalentTo(data.Layers.ToList());
        read.Styles.ToList().ShouldBeEquivalentTo(data.Styles.ToList());
        read.Spans.ToList().ShouldBeEquivalentTo(data.Spans.ToList());
        read.BulkTags.ToList().ShouldBeEquivalentTo(data.BulkTags.ToList());
    }

    [Fact]
    public void A_rule_may_name_only_a_group_of_the_files()
    {
        var data = Data() with { Groups = [new ColorGroupSeedLine { SeedKey = Key, Name = "Flüche", Keys = "H0779" }] };
        data.BulkTags[0].Classes = "";
        data.BulkTags[0].Keys = "";
        data.BulkTags[0].Groups = Key;

        ColorLayerSeedFiles.Validate(data);
        Should.Throw<InvalidDataException>(() => ColorLayerSeedFiles.Validate(data with { Groups = [] })).Message.ShouldContain("unknown word group");
    }

    public static TheoryData<string, Action<ColorLayerSeedData>> Broken => new()
    {
        { "twice key", d => d.BulkTags[0].ExcludedKeys = "H4397H" },
        { "unnormalized key", d => d.BulkTags[0].Keys = "h4397H" },
        { "unknown class", d => d.BulkTags[0].Classes = "animal" },
        { "rule without target", d => (d.BulkTags[0].Classes, d.BulkTags[0].Keys) = ("", "") },
        { "exception", d => d.BulkTags[0].Exceptions = "1016007.2.0" },
        { "rule style", d => d.BulkTags[0].Style = 3 },
        { "span style", d => d.Spans[0].Style = 3 },
        { "span without words", d => d.Spans[0].Words = "" },
        { "span word twice", d => d.Spans[0].Words = "1001001.1.0.0123abcd 1001001.1.0.0123abcd" },
        { "other testament", d => d.Spans[0].Words = "43001001.1.0.0123abcd" },
        { "correction in another chapter", d => d.Spans[0].German = "+1002001.2.0123abcd" },
        { "correction without sign", d => d.Spans[0].German = "1001001.2.0123abcd" },
        { "chapter", d => d.Spans[0].Chapter = 51 },
        { "colour", d => d.Styles[0].Underline = "violet" },
        { "no mark", d => d.Styles[0].Underline = null },
        { "style numbers", d => d.Styles[0].Style = 4 },
        { "style layer", d => d.Styles[0].Layer = "x" },
        { "seed key", d => d.Layers[0].SeedKey = Key.ToUpperInvariant() },
        { "no name", d => d.Layers[0].Name = " " },
        { "long name", d => d.Layers[0].Name = new string('x', 81) },
    };

    [Theory]
    [MemberData(nameof(Broken), DisableDiscoveryEnumeration = true)]
    public void A_broken_file_is_refused(string what, Action<ColorLayerSeedData> breakIt)
    {
        var data = Data();
        ColorLayerSeedFiles.Validate(data);

        breakIt(data);

        Should.Throw<InvalidDataException>(() => ColorLayerSeedFiles.Validate(data), what);
    }
}
