using System.Globalization;

namespace UnshackledWord.Domain.Models.PrintLayouts;

/// <summary>
/// A set of chapters as text: ranges of <c>book * 1000 + chapter</c> separated by spaces, e.g. <c>19001-19150 20010-20029</c>. The normal form
/// is sorted and merged, so that equal sets are equal texts (settings are compared, stored and exported as this text).
/// </summary>
public static class PrintChapterRanges
{
    private const int Books = 66;
    private const int MaxChapter = 150;
    private const int MaxTokens = 2000;

    /// <summary>False if a part is no chapter, or a range that is empty or leaves its Bible book.</summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = string.Empty;
        var tokens = (input ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length > MaxTokens) return false;

        var chapters = new SortedSet<int>();
        foreach (var token in tokens)
        {
            var parts = token.Split('-');
            if (parts.Length > 2 || !TryChapter(parts[0], out var first) || !TryChapter(parts[^1], out var last)
                || last < first || first / 1000 != last / 1000)
            {
                return false;
            }

            for (var chapter = first; chapter <= last; chapter++) chapters.Add(chapter);
        }

        var ranges = new List<(int First, int Last)>();
        foreach (var chapter in chapters)
        {
            if (ranges.Count > 0 && ranges[^1].Last == chapter - 1) ranges[^1] = (ranges[^1].First, chapter);
            else ranges.Add((chapter, chapter));
        }

        normalized = string.Join(' ', ranges.Select(r => r.First == r.Last
            ? r.First.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{r.First}-{r.Last}")));

        return true;
    }

    private static bool TryChapter(string text, out int chapter) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out chapter)
        && chapter / 1000 is >= 1 and <= Books && chapter % 1000 is >= 1 and <= MaxChapter;
}
