using System.Globalization;
using System.Text;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Spelling of a surface form for the Grammatik page (roadmap 0037, 02-decisions.md "Spelling variants"). <see cref="Display"/> removes punctuation
/// (<c>λῦσαι.¶</c> → <c>λῦσαι</c>, brackets, ¬) and composes to NFC, so canonically equal spellings (oxia vs tonos, combining iota subscript) are one.
/// <see cref="Key"/> groups spellings of one code: lowercase, grave → acute; Hebrew/Aramaic also without accents (cantillation, meteg).
/// Movable nu (ἐστίν/ἐστί), elision (ἀλλ᾽ keeps its mark) and Hebrew pausal forms are different keys on purpose: they stay separate forms.
/// </summary>
public static class FormKeyNormalizer
{
    private const char CombiningGrave = '̀';
    private const char CombiningAcute = '́';

    /// <summary>The source form without punctuation and paragraph marks, NFC, inner whitespace collapsed; empty when nothing is left.</summary>
    public static string Display(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var text = raw.Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var c in text)
        {
            if (IsRemoved(c))
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>The grouping key of a form: <see cref="Display"/>, lowercase, grave → acute; for <paramref name="language"/> hbo/arc without accents.</summary>
    public static string Key(string? raw, string language)
    {
        var display = Display(raw);
        if (display.Length == 0)
        {
            return display;
        }

        var hebrew = language is LemmaLanguage.Hebrew or LemmaLanguage.Aramaic;
        var decomposed = display.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (hebrew && IsHebrewAccent(c))
            {
                continue;
            }

            builder.Append(c == CombiningGrave ? CombiningAcute : char.ToLowerInvariant(c));
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Unicode punctuation (. , ; · ¶ [ ] maqaf, sof pasuq …) and ¬; apostrophes that mark elision stay (U+2019, U+02BC; U+1FBD is no punctuation).</summary>
    private static bool IsRemoved(char c)
    {
        if (c is '’' or 'ʼ')
        {
            return false;
        }

        if (c == '¬')
        {
            return true;
        }

        return char.GetUnicodeCategory(c) is UnicodeCategory.OtherPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation
            or UnicodeCategory.DashPunctuation or UnicodeCategory.ConnectorPunctuation or UnicodeCategory.InitialQuotePunctuation
            or UnicodeCategory.FinalQuotePunctuation;
    }

    /// <summary>Cantillation accents U+0591–U+05AF and meteg/silluq U+05BD; vowels and dagesh stay.</summary>
    private static bool IsHebrewAccent(char c) => c is >= '֑' and <= '֯' or 'ֽ';
}
