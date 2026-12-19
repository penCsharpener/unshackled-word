using System.Text.RegularExpressions;
using UnshackledWord.Domain.Models.DataQuality;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>A Strong's token of the lemma search: <c>G3089</c>, <c>h6965b</c> or the prefix <c>G30</c>.</summary>
/// <param name="Letter"><c>G</c> or <c>H</c>.</param>
/// <param name="Digits">The digits as typed (prefix semantics).</param>
/// <param name="Suffix">Upper-case letter of a meaning variant or empty.</param>
public sealed partial record StrongsToken(char Letter, string Digits, string Suffix)
{
    private int Number => int.Parse(Digits, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// True when <paramref name="key"/> (<c>G3089</c>, <c>H6965B</c>) is this number (leading zeros ignored; with a suffix, the suffix must equal too). Fewer than four typed
    /// digits are a prefix only: <c>G30</c> lists G3000 to G3099, not G0030; <c>G0030</c> is G0030.
    /// </summary>
    public bool IsExact(string key) => Digits.Length >= 4 && SameLetter(key) && TryParse(key, out var letter, out var digits, out var suffix)
        && letter == Letter && int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) == Number
        && (Suffix.Length == 0 || string.Equals(Suffix, suffix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Exact, or (without suffix) the typed digits are the start of the key's digits: <c>G30</c> matches <c>G3000</c> to <c>G3099</c>.</summary>
    public bool Matches(string key)
    {
        if (IsExact(key))
        {
            return true;
        }

        return Suffix.Length == 0 && SameLetter(key) && TryParse(key, out var letter, out var digits, out _) && letter == Letter
            && digits.StartsWith(Digits, StringComparison.Ordinal);
    }

    // Cheap test before the regex: the search runs this for every key of every group
    private bool SameLetter(string key) => key.Length > 0 && char.ToUpperInvariant(key[0]) == Letter;

    /// <summary>Splits a stored key such as <c>G3089</c> or <c>H6965B</c>.</summary>
    public static bool TryParse(string key, out char letter, out string digits, out string suffix)
    {
        letter = '\0';
        digits = suffix = string.Empty;
        var m = KeyRegex().Match(key);
        if (!m.Success)
        {
            return false;
        }

        letter = char.ToUpperInvariant(m.Groups[1].Value[0]);
        digits = m.Groups[2].Value;
        suffix = m.Groups[3].Value.ToUpperInvariant();

        return true;
    }

    [GeneratedRegex(@"^([GHgh])(\d{1,5})([A-Za-z]?)$")]
    private static partial Regex KeyRegex();
}

/// <summary>Tokenised lemma search text (roadmap 0037.2): Strong's tokens and folded word tokens.</summary>
/// <param name="Strongs">Every token matching <c>^[GH]\d+[A-Z]?$</c>.</param>
/// <param name="Words">The other tokens, folded by <see cref="TranslitFolding.FoldScript"/> (lower case, no accents, ς→σ).</param>
/// <param name="LatinWords">The same tokens folded by <see cref="TranslitFolding.Latin"/> for transliteration ("luō" and "luo" meet).</param>
public sealed record LemmaSearchQuery(IReadOnlyList<StrongsToken> Strongs, IReadOnlyList<string> Words, IReadOnlyList<string> LatinWords)
{
    public const int MaxLength = 100;

    public bool IsEmpty => Strongs.Count == 0 && Words.Count == 0;

    public static LemmaSearchQuery Parse(string? q)
    {
        var strongs = new List<StrongsToken>();
        var words = new List<string>();
        var latin = new List<string>();
        var text = q is null ? string.Empty : q.Length > MaxLength ? q[..MaxLength] : q;
        foreach (var raw in text.Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (StrongsToken.TryParse(raw, out var letter, out var digits, out var suffix))
            {
                strongs.Add(new StrongsToken(letter, digits, suffix));
                continue;
            }

            var word = TranslitFolding.FoldScript(raw);
            if (word.Length == 0)
            {
                continue;
            }

            words.Add(word);
            latin.Add(TranslitFolding.Latin(raw));
        }

        return new LemmaSearchQuery(strongs, words, latin);
    }
}
