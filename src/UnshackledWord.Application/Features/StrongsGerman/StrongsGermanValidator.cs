using System.Text;
using System.Text.RegularExpressions;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;

namespace UnshackledWord.Application.Features.StrongsGerman;

/// <summary><see cref="Text"/> is the cleaned German text to store; null when <see cref="Reason"/> says why the answer is rejected.</summary>
public sealed record StrongsGermanVerdict(string? Text, string? Reason)
{
    public bool Ok => Text is not null;
}

/// <summary>
/// Checks one German answer against its English source (roadmap 0036.2, pure). Rejected answers are never stored (precision over coverage). Rules: not empty and at most
/// 20000 characters; no markup the English does not have (tags, entities, code fences, bold); the same number of non-empty lines; length ratio 0.4 to 3 (English under 20
/// characters: German at most 120); the same Strong's numbers (G1234, H1254A), chapter:verse references and Greek/Hebrew words (as multisets); not an unchanged copy.
/// </summary>
public static partial class StrongsGermanValidator
{
    public const double MinRatio = 0.4;
    public const double MaxRatio = 3.0;
    public const int ShortEnglish = 20;
    public const int MaxShortGerman = 120;

    [GeneratedRegex(@"<[A-Za-z/!][^>]*>|&(?:#\d+|#x[0-9A-Fa-f]+|[A-Za-z]+);|```|\*\*")]
    private static partial Regex MarkupRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9])[GH][0-9]{1,5}[A-Za-z]?(?![A-Za-z0-9])")]
    private static partial Regex StrongsRegex();

    [GeneratedRegex(@"(?<![0-9])[0-9]{1,3}:[0-9]{1,3}(?:[-–][0-9]{1,3})?(?![0-9])")]
    private static partial Regex ReferenceRegex();

    [GeneratedRegex(@"[\p{IsGreek}\p{IsGreekExtended}\p{IsHebrew}][\p{IsGreek}\p{IsGreekExtended}\p{IsHebrew}\p{M}]*")]
    private static partial Regex OriginalWordRegex();

    /// <summary>LF line breaks, trailing spaces and empty lines removed.</summary>
    public static string Clean(string? text) =>
        string.Join('\n', (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0)).Trim();

    public static StrongsGermanVerdict Check(string english, string? german)
    {
        var source = Clean(english);
        var text = Clean(german);

        if (text.Length == 0)
        {
            return Reject("Empty answer.");
        }

        if (text.Length > StrongsGermanText.MaxTextLength)
        {
            return Reject($"Longer than {StrongsGermanText.MaxTextLength} characters.");
        }

        if (MarkupRegex().Matches(text).Count > MarkupRegex().Matches(source).Count)
        {
            return Reject("Leftover markup (tags, entities, code fences or bold marks) that the English text does not have.");
        }

        var sourceLines = source.Split('\n').Length;
        var textLines = text.Split('\n').Length;

        if (sourceLines != textLines)
        {
            return Reject($"The line breaks changed: {sourceLines} lines in the English text, {textLines} in the answer.");
        }

        if (source.Length >= ShortEnglish)
        {
            var ratio = (double)text.Length / source.Length;

            if (ratio is < MinRatio or > MaxRatio)
            {
                return Reject($"Length ratio {ratio:0.00} is outside {MinRatio} to {MaxRatio}.");
            }
        }
        else if (text.Length > MaxShortGerman)
        {
            return Reject($"A short English text became {text.Length} characters.");
        }

        if (Differs(StrongsRegex(), source, text) is { } strongs)
        {
            return Reject($"Strong's numbers differ ({strongs}).");
        }

        if (Differs(ReferenceRegex(), source, text) is { } reference)
        {
            return Reject($"Bible references differ ({reference}).");
        }

        if (Differs(OriginalWordRegex(), source.Normalize(NormalizationForm.FormC), text.Normalize(NormalizationForm.FormC)) is { } word)
        {
            return Reject($"Greek or Hebrew words differ ({word}).");
        }

        if (source.Length > ShortEnglish && string.Equals(source, text, StringComparison.Ordinal))
        {
            return Reject("The answer is the unchanged English text.");
        }

        return new StrongsGermanVerdict(text, null);
    }

    private static StrongsGermanVerdict Reject(string reason) => new(null, reason);

    /// <summary>Null when both texts hold the same matches (as multisets); otherwise the first difference.</summary>
    private static string? Differs(Regex regex, string source, string text)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (Match m in regex.Matches(source))
        {
            counts[m.Value] = counts.GetValueOrDefault(m.Value) + 1;
        }

        foreach (Match m in regex.Matches(text))
        {
            counts[m.Value] = counts.GetValueOrDefault(m.Value) - 1;
        }

        var diff = counts.Where(kv => kv.Value != 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).FirstOrDefault();

        return diff.Key is null ? null : diff.Value > 0 ? $"missing {diff.Key}" : $"added {diff.Key}";
    }
}
