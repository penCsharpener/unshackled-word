using UnshackledWord.Seeding.Speakers;

namespace UnshackledWord.Tooling.SeedDb.Tests.Speakers;

public class SpeakerSourceReaderTests
{
    [Fact]
    public void Words_skip_the_quote_markers_and_split_the_reference()
    {
        var words = SpeakerSourceReader.ReadWords(new StringReader(
            "depth\tid\tclearId\tusfm\ttextContent\n1\t010010030011\to010010030011\tGEN 1:3!1-1\tוַ\n+++ ==> START QUOTE\n2\t010010030031\to010010030031\tGEN 1:3!3-1\tיְהִ֣י\n--- ==> END QUOTE\n"));

        words.Count.ShouldBe(2);
        words[1].ShouldBe(new SpeakerListWord("010010030031", "o010010030031", new SpeakerVerse(1, 1, 3), 3, "יְהִ֣י", 2));
    }

    [Fact]
    public void An_unexpected_line_is_an_error() =>
        Should.Throw<InvalidDataException>(() => SpeakerSourceReader.ReadWords(new StringReader("depth\tid\tclearId\tusfm\ttextContent\nabc\n")));

    [Fact]
    public void Spans_are_read_by_column_name()
    {
        const string header = "KEY\tSTART VS\tEND VS\tSPEAKER (FCBH)\tALT SPEAKER (FCBH)\tPROJECTION START\tPROJECTION END\tCLEAR START\tCLEAR END\tSPEAKER REFERENT LABEL (CLEAR)";
        var span = SpeakerSourceReader.ReadSpans(new StringReader(
            header + "\nk\tJHN 14:9\tJHN 14:21\tJesus\tThomas\tJHN 14:9\tJHN 14:10\tn\tn43014021029\tChrist Jesus\n")).Single();

        span.ShouldBe(new SpeakerSpan("k", "Jesus", "Thomas", "n", "n43014021029", new SpeakerVerse(43, 14, 9), new SpeakerVerse(43, 14, 10),
            new SpeakerVerse(43, 14, 9), new SpeakerVerse(43, 14, 21), "Christ Jesus"));
    }

    [Fact]
    public void Glyssen_skips_comments_and_expands_verse_ranges()
    {
        var lines = SpeakerSourceReader.ReadGlyssen(new StringReader(
            "Control File Version\t171\n#\tC\tV\tCharacter ID\nGEN\t1\t9-10\tGod\t\t\tNormal\tJesus\t\tUnspecified\n"));

        lines.ShouldBe([new GlyssenLine(new SpeakerVerse(1, 1, 9), "God", "Normal", "Jesus"), new GlyssenLine(new SpeakerVerse(1, 1, 10), "God", "Normal", "Jesus")]);
    }

    [Fact]
    public void Speaker_cells_are_split_trimmed_and_without_repeats() =>
        SpeakerSourceReader.SplitNames("Isaiah / God/Isaiah").ShouldBe(["Isaiah", "God"]);
}
