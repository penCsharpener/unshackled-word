namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

/// <summary>
/// The table filter of a <c>form-fill</c> run (roadmap 0037.11): a table id of the paradigm layout (<c>finite.indicative.active</c>) or a prefix with a trailing
/// <c>.*</c> (<c>finite.indicative.*</c>, <c>participle.*</c>); null or empty = every table.
/// </summary>
public sealed record FormFillTableFilter(string Pattern)
{
    public const int MaxLength = 80;

    /// <summary>Null filter (every table) for empty text; null with an error for an unusable pattern.</summary>
    public static bool TryParse(string? text, out FormFillTableFilter? filter, out string? error)
    {
        filter = null;
        error = null;
        var pattern = text?.Trim();

        if (string.IsNullOrEmpty(pattern) || pattern == "*")
        {
            return true;
        }

        var body = pattern.EndsWith(".*", StringComparison.Ordinal) ? pattern[..^2] : pattern;

        if (pattern.Length > MaxLength || body.Length == 0 || body.Split('.').Any(p => p.Length == 0 || !p.All(char.IsAsciiLetter)))
        {
            error = "tableFilter must be a table id (finite.indicative.active) or a prefix ending in .* (finite.indicative.*, participle.*).";

            return false;
        }

        filter = new FormFillTableFilter(pattern);

        return true;
    }

    public bool Matches(string tableId) => Pattern.EndsWith(".*", StringComparison.Ordinal)
        ? tableId == Pattern[..^2] || tableId.StartsWith(Pattern[..^1], StringComparison.Ordinal)
        : tableId == Pattern;
}
