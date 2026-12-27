using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Seeding.Macula;

/// <summary>
/// Reads the MACULA token TSVs (roadmap 0033.3) as a stream: <c>macula-greek-Nestle1904.tsv</c> (one row per word) and <c>macula-hebrew.tsv</c>
/// (one row per morpheme). Columns are found by their header name. The SBLGNT text and the MARBLE word senses are not read. Referent ids are
/// split on spaces and the few semicolons the source uses and normalized to <c>xml:id</c>: the Hebrew <c>participantref</c>/<c>subjref</c> drop the <c>o</c> prefix, which is added back.
/// A malformed row throws a <see cref="FormatException"/> naming the line.
/// </summary>
public static class MaculaTsvParser
{
    private const char Tab = '\t';

    public static IEnumerable<MaculaToken> ParseGreek(TextReader reader) => Parse(reader, hebrew: false);

    public static IEnumerable<MaculaToken> ParseHebrew(TextReader reader) => Parse(reader, hebrew: true);

    private static IEnumerable<MaculaToken> Parse(TextReader reader, bool hebrew)
    {
        var header = reader.ReadLine() ?? throw new FormatException("MACULA TSV is empty.");
        var columns = header.Split(Tab).Select((name, index) => (name, index)).ToDictionary(c => c.name, c => c.index);

        int Column(string name) => columns.TryGetValue(name, out var index) ? index : throw new FormatException($"MACULA TSV has no column '{name}'.");

        int OptionalColumn(string name) => columns.GetValueOrDefault(name, -1);

        var greekColumn = OptionalColumn("greek");
        var greekStrongsColumn = OptionalColumn("greekstrong");
        var glossColumn = OptionalColumn("gloss");
        var idColumn = Column("xml:id");
        var refColumn = Column("ref");
        var classColumn = Column("class");
        var textColumn = Column("text");
        var subjectColumn = Column("subjref");
        var referentColumn = Column(hebrew ? "participantref" : "referent");

        var lineNo = 1;
        while (reader.ReadLine() is { } line)
        {
            lineNo++;
            if (line.Length == 0)
            {
                continue;
            }

            var cells = line.Split(Tab);
            string Cell(int index) => index >= 0 && index < cells.Length ? cells[index] : string.Empty;

            var id = Cell(idColumn);
            if (id.Length == 0 || !TryParseRef(Cell(refColumn), out var bookId, out var chapter, out var verse, out var wordNo))
            {
                throw new FormatException($"MACULA TSV line {lineNo}: bad xml:id or ref '{Cell(refColumn)}'.");
            }

            int? morphemeNo = null;
            if (hebrew)
            {
                // o + book 2, chapter 3, verse 3, word 3 digits, then the morpheme digit (a few ids carry a trailing letter)
                morphemeNo = id.Length > 12 && char.IsAsciiDigit(id[12]) ? id[12] - '0' : throw new FormatException($"MACULA TSV line {lineNo}: no morpheme digit in '{id}'.");
            }

            yield return new MaculaToken(id, bookId, chapter, verse, wordNo, morphemeNo, Cell(textColumn), Cell(classColumn),
                SplitIds(Cell(referentColumn), hebrew), SplitIds(Cell(subjectColumn), hebrew),
                Greek: Cell(greekColumn), GreekStrongs: Cell(greekStrongsColumn), Gloss: Cell(glossColumn));
        }
    }

    private static string[] SplitIds(string cell, bool hebrew)
    {
        var ids = cell.Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hebrew)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                ids[i] = ids[i][0] == 'o' ? ids[i] : "o" + ids[i];
            }
        }

        return ids;
    }

    /// <summary>Parses <c>GEN 1:11!13</c>.</summary>
    public static bool TryParseRef(string value, out int bibleBookId, out int chapter, out int verse, out int wordNo)
    {
        bibleBookId = chapter = verse = wordNo = 0;
        var space = value.IndexOf(' ');
        var colon = value.IndexOf(':');
        var bang = value.IndexOf('!');
        return space == 3 && colon > space && bang > colon
               && MaculaBookCodes.TryGetId(value[..space], out bibleBookId)
               && int.TryParse(value.AsSpan(space + 1, colon - space - 1), out chapter)
               && int.TryParse(value.AsSpan(colon + 1, bang - colon - 1), out verse)
               && int.TryParse(value.AsSpan(bang + 1), out wordNo);
    }
}
