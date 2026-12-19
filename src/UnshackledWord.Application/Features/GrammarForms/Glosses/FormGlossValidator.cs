using System.Text.RegularExpressions;

namespace UnshackledWord.Application.Features.GrammarForms.Glosses;

/// <summary>The verdict on one asked code: <see cref="Gloss"/> is the cleaned gloss to store, null when <see cref="Reason"/> says why it is rejected.</summary>
public sealed record FormGlossVerdict(FormGlossCode Code, string? Gloss, string? Reason)
{
    public bool Ok => Gloss is not null;
}

/// <summary>An answered code that was not asked (reported, never stored).</summary>
public sealed record FormGlossExtra(string Code, string Suffix, string Reason);

public sealed record FormGlossCheck(IReadOnlyList<FormGlossVerdict> Verdicts, IReadOnlyList<FormGlossExtra> Extras);

/// <summary>
/// Checks the answer of one <c>form-gloss</c> call against the asked codes (roadmap 0037.7, pure). Rejected glosses are never stored (precision over coverage). Rules:
/// every asked code answered exactly once (missing and twice-answered codes are rejected), no extra codes (listed, not stored); the gloss is not empty, one line, at most
/// 200 characters, without Greek or Hebrew letters, markup, quotation marks around it or alternatives separated by <c>;</c>.
/// </summary>
public static partial class FormGlossValidator
{
    public const int MaxLength = 200;

    public const string Missing = "No gloss for this code.";
    public const string Twice = "More than one gloss for this code.";
    public const string Extra = "Code not in the package.";
    public const string Empty = "Empty gloss.";

    [GeneratedRegex(@"[\p{IsGreek}\p{IsGreekExtended}\p{IsHebrew}]")]
    private static partial Regex OriginalLetterRegex();

    [GeneratedRegex(@"<[A-Za-z/!][^>]*>|\*\*|`|&(?:#\d+|[A-Za-z]+);")]
    private static partial Regex MarkupRegex();

    public static FormGlossCheck Check(IReadOnlyList<FormGlossCode> asked, IReadOnlyList<FormGlossAnswer> answers)
    {
        var askedIds = asked.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var byId = answers.GroupBy(a => Id(a.Code, a.Suffix)).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var verdicts = new List<FormGlossVerdict>();

        foreach (var code in asked)
        {
            if (!byId.TryGetValue(code.Id, out var given))
            {
                verdicts.Add(new FormGlossVerdict(code, null, Missing));
            }
            else if (given.Select(g => Clean(g.Gloss)).Distinct(StringComparer.Ordinal).Count() > 1)
            {
                verdicts.Add(new FormGlossVerdict(code, null, Twice));
            }
            else
            {
                var problem = CheckGloss(given[0].Gloss, out var cleaned);
                verdicts.Add(new FormGlossVerdict(code, problem is null ? cleaned : null, problem));
            }
        }

        var extras = byId.Keys
            .Where(id => !askedIds.Contains(id))
            .Select(id => byId[id][0])
            .Select(a => new FormGlossExtra(a.Code, a.Suffix, Extra))
            .ToList();

        return new FormGlossCheck(verdicts, extras);
    }

    /// <summary>The broken rule of one gloss, or null with the cleaned gloss.</summary>
    public static string? CheckGloss(string? gloss, out string cleaned)
    {
        cleaned = Clean(gloss);

        if (cleaned.Length == 0)
        {
            return Empty;
        }

        if (cleaned.Length > MaxLength)
        {
            return $"Longer than {MaxLength} characters.";
        }

        if (cleaned.Contains('\n'))
        {
            return "More than one line.";
        }

        if (OriginalLetterRegex().IsMatch(cleaned))
        {
            return "Contains Greek or Hebrew letters: write German only.";
        }

        if (MarkupRegex().IsMatch(cleaned))
        {
            return "Contains markup.";
        }

        if (cleaned.Contains(';'))
        {
            return "Alternatives separated by ';': give one rendering.";
        }

        if (cleaned.Length >= 2 && cleaned[0] is '"' or '„' or '\'' && cleaned[^1] is '"' or '“' or '\'')
        {
            return "Quotation marks around the gloss.";
        }

        return null;
    }

    /// <summary>Trimmed, LF line breaks, inner runs of spaces collapsed.</summary>
    public static string Clean(string? gloss)
    {
        var lines = (gloss ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Select(l => string.Join(' ', l.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            .Where(l => l.Length > 0);

        return string.Join('\n', lines).Trim();
    }

    private static string Id(string code, string suffix) => suffix.Length == 0 ? code : code + "|" + suffix;
}
