using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>A verse in the counting of the file it comes from.</summary>
public sealed record SpeakerVerse(int BibleBookId, int Chapter, int Verse) : IComparable<SpeakerVerse>
{
    public int CompareTo(SpeakerVerse? other) => other is null ? 1 : (BibleBookId, Chapter, Verse).CompareTo((other.BibleBookId, other.Chapter, other.Verse));
}

/// <summary>One line of the word list: a Greek word or a Hebrew morpheme. <see cref="Depth"/> is the quotation depth (1 = narration, 2 or more = quoted, 0 = none).</summary>
public sealed record SpeakerListWord(string Id, string ClearId, SpeakerVerse Verse, int WordNo, string Text, int Depth);

/// <summary>
/// One speaker span: the speaker cells as written (several names joined with "/"), the clear ids of the first and last word, the verses those words are
/// searched in (<see cref="StartVerse"/>, <see cref="EndVerse"/>: the projection) and the verses of the whole speech (<see cref="FirstVerse"/>, <see cref="LastVerse"/>).
/// <see cref="ReferentLabel"/> is the English gloss of who the speech verb refers to ("Jews (the Jewish people)", "woman", several joined with ","; empty when unknown).
/// </summary>
public sealed record SpeakerSpan(
    string Key,
    string Speaker,
    string AltSpeaker,
    string StartId,
    string EndId,
    SpeakerVerse StartVerse,
    SpeakerVerse EndVerse,
    SpeakerVerse FirstVerse,
    SpeakerVerse LastVerse,
    string ReferentLabel = "");

/// <summary>One line of Glyssen's <c>CharacterVerse.txt</c>, one verse of it.</summary>
public sealed record GlyssenLine(SpeakerVerse Verse, string Character, string QuoteType, string DefaultCharacter = "");

/// <summary>Reads the three files of roadmap 0041.3. Pure. The quote markers of the word list and the comment lines of Glyssen are skipped.</summary>
public static class SpeakerSourceReader
{
    public static List<SpeakerListWord> ReadWords(TextReader reader)
    {
        var words = new List<SpeakerListWord>(650_000);
        var header = reader.ReadLine()?.TrimStart('﻿');
        if (header != "depth\tid\tclearId\tusfm\ttextContent")
        {
            throw new InvalidDataException($"Unexpected header of the speaker word list: '{header}'.");
        }

        var lineNo = 1;
        while (reader.ReadLine() is { } line)
        {
            lineNo++;
            var cells = line.Split('\t');
            if (cells.Length != 5)
            {
                if (line.Length == 0 || line.Contains("QUOTE", StringComparison.Ordinal))
                {
                    continue;
                }

                throw new InvalidDataException($"Line {lineNo} of the speaker word list has {cells.Length} cells.");
            }

            // usfm: "GEN 1:1!2-1" = verse, word number, morpheme number
            var reference = cells[3];
            var bang = reference.IndexOf('!');
            var dash = reference.IndexOf('-', bang + 1);
            var verse = ParseVerse(reference[..bang]);
            var wordNo = int.Parse(reference.AsSpan(bang + 1, (dash < 0 ? reference.Length : dash) - bang - 1), System.Globalization.CultureInfo.InvariantCulture);
            words.Add(new SpeakerListWord(cells[1], cells[2], verse, wordNo, cells[4], int.Parse(cells[0], System.Globalization.CultureInfo.InvariantCulture)));
        }

        return words;
    }

    public static List<SpeakerSpan> ReadSpans(TextReader reader)
    {
        var header = (reader.ReadLine() ?? string.Empty).TrimStart('﻿').Split('\t');
        int Column(string name)
        {
            var index = Array.IndexOf(header, name);
            return index >= 0 ? index : throw new InvalidDataException($"The speaker spans file has no column '{name}'.");
        }

        var (key, startVs, endVs, speaker, alt, projectionStart, projectionEnd, start, end, referent) = (
            Column("KEY"), Column("START VS"), Column("END VS"), Column("SPEAKER (FCBH)"), Column("ALT SPEAKER (FCBH)"),
            Column("PROJECTION START"), Column("PROJECTION END"), Column("CLEAR START"), Column("CLEAR END"), Column("SPEAKER REFERENT LABEL (CLEAR)"));
        var spans = new List<SpeakerSpan>(8_000);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var c = line.Split('\t');
            spans.Add(new SpeakerSpan(c[key], c[speaker], c[alt], c[start].Trim(), c[end].Trim(),
                ParseVerse(c[projectionStart]), ParseVerse(c[projectionEnd]), ParseVerse(c[startVs]), ParseVerse(c[endVs]), c[referent].Trim()));
        }

        return spans;
    }

    /// <summary>A verse cell of a range ("9-10") gives one line per verse.</summary>
    public static List<GlyssenLine> ReadGlyssen(TextReader reader)
    {
        var lines = new List<GlyssenLine>(25_000);
        while (reader.ReadLine() is { } line)
        {
            var c = line.TrimStart('﻿').Split('\t');
            if (c.Length < 7 || c[0].StartsWith('#') || !MaculaBookCodes.TryGetId(c[0], out var book))
            {
                continue;
            }

            var range = c[2].Split('-');
            var chapter = int.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture);
            var first = int.Parse(range[0], System.Globalization.CultureInfo.InvariantCulture);
            var last = int.Parse(range[^1], System.Globalization.CultureInfo.InvariantCulture);
            for (var verse = first; verse <= last; verse++)
            {
                lines.Add(new GlyssenLine(new SpeakerVerse(book, chapter, verse), c[3].Trim(), c[6].Trim(), c.Length > 7 ? c[7].Trim() : string.Empty));
            }
        }

        return lines;
    }

    /// <summary>"JHN 3:16".</summary>
    public static SpeakerVerse ParseVerse(string reference)
    {
        var space = reference.IndexOf(' ');
        var colon = reference.IndexOf(':');
        if (space < 0 || colon < space || !MaculaBookCodes.TryGetId(reference[..space], out var book))
        {
            throw new InvalidDataException($"Unreadable verse reference '{reference}'.");
        }

        return new SpeakerVerse(book,
            int.Parse(reference.AsSpan(space + 1, colon - space - 1), System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(reference.AsSpan(colon + 1), System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The names of a speaker cell: split at "/", trimmed, without repeats.</summary>
    public static List<string> SplitNames(string cell) =>
        cell.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
}
