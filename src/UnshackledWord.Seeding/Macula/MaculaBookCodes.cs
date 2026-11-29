namespace UnshackledWord.Seeding.Macula;

/// <summary>The three-letter book codes of the MACULA <c>ref</c> column mapped to <c>BibleBookId</c> (1 = Genesis … 66 = Revelation).</summary>
public static class MaculaBookCodes
{
    private static readonly string[] Codes =
    [
        "GEN", "EXO", "LEV", "NUM", "DEU", "JOS", "JDG", "RUT", "1SA", "2SA", "1KI", "2KI", "1CH", "2CH", "EZR", "NEH", "EST",
        "JOB", "PSA", "PRO", "ECC", "SNG", "ISA", "JER", "LAM", "EZK", "DAN", "HOS", "JOL", "AMO", "OBA", "JON", "MIC", "NAM",
        "HAB", "ZEP", "HAG", "ZEC", "MAL",
        "MAT", "MRK", "LUK", "JHN", "ACT", "ROM", "1CO", "2CO", "GAL", "EPH", "PHP", "COL", "1TH", "2TH", "1TI", "2TI", "TIT",
        "PHM", "HEB", "JAS", "1PE", "2PE", "1JN", "2JN", "3JN", "JUD", "REV",
    ];

    private static readonly Dictionary<string, int> Lookup =
        Codes.Select((code, index) => (code, id: index + 1)).ToDictionary(x => x.code, x => x.id, StringComparer.OrdinalIgnoreCase);

    /// <summary>The three-letter code of a book id (1 to 66).</summary>
    public static string GetCode(int bibleBookId) => Codes[bibleBookId - 1];

    public static bool TryGetId(string code, out int bibleBookId) => Lookup.TryGetValue(code, out bibleBookId);
}
