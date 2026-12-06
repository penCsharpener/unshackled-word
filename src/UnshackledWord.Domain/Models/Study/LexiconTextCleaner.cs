using System.Net;
using System.Text.RegularExpressions;

namespace UnshackledWord.Domain.Models.Study;

/// <summary>Strips markup from STEP lexicon text and shortens it for display. Formatting only, the wording is untouched.</summary>
public static partial class LexiconTextCleaner
{
    [GeneratedRegex("<[^>]*>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakRegex();

    /// <summary>
    /// Like <see cref="Clean"/>, but every <c>&lt;br&gt;</c> becomes a line break (<c>\n</c>) instead of a space, so the outline of STEP entries ("1) to create",
    /// "1a) (Qal) …") survives as plain text; empty lines are dropped. The result is plain text, never markup (roadmap 0036).
    /// </summary>
    public static (string Text, bool Truncated) CleanLines(string? raw, int maxLength = 3000)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (string.Empty, false);
        }

        var lines = BreakRegex().Split(raw)
            .Select(line => Clean(line, int.MaxValue).Text)
            .Where(line => line.Length > 0);
        var text = string.Join('\n', lines);

        if (text.Length <= maxLength)
        {
            return (text, false);
        }

        var cut = text.LastIndexOfAny([' ', '\n'], maxLength - 1);
        var head = cut > 0 ? text[..cut] : text[..maxLength];
        return (head.TrimEnd(',', ';', ':', ' ', '\n') + "…", true);
    }

    public static (string Text, bool Truncated) Clean(string? raw, int maxLength = 600)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (string.Empty, false);
        }

        // Tags become spaces so "x</b><br/>y" does not glue words together; spaces before punctuation are repaired below.
        var text = TagRegex().Replace(raw, " ");
        text = WebUtility.HtmlDecode(text);
        text = WhitespaceRegex().Replace(text, " ").Trim();
        text = Regex.Replace(text, @" +([,.;:!?)])", "$1");

        if (text.Length <= maxLength)
        {
            return (text, false);
        }

        var cut = text.LastIndexOf(' ', maxLength - 1);
        var head = cut > 0 ? text[..cut] : text[..maxLength];
        return (head.TrimEnd(',', ';', ':', ' ') + "…", true);
    }
}
