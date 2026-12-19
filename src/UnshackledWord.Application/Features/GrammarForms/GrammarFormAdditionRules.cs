using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>One row of <c>LemmaFormAdditions</c> (roadmap 0037.6b): a form a maintainer added to a lemma group; <see cref="Suffix"/> is empty when there is none.</summary>
public sealed record GrammarFormAddition(
    int Id,
    string LemmaKey,
    string Strongs,
    string Code,
    string Suffix,
    string Form,
    string FormKey,
    string Source,
    int? UserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>A checked addition, ready to store: the decoded keys and paradigm group of its code, the display form and its key.</summary>
public sealed record GrammarFormAdditionCandidate(string Strongs, string Code, string Suffix, string Form, string FormKey, MorphologyKeys Keys, string ParadigmGroup);

/// <summary>
/// The pure rules of added forms (roadmap 0037.6b): the code must decode (Greek Robinson code, Hebrew/Aramaic root segment) to a paradigm group and to the part of speech
/// of the lemma group, the form must be letters of the group's language, the Strong's variant must belong to the group. <see cref="ToRow"/> turns a stored addition into
/// its <c>LemmaForms</c> row (<c>Corpus = added</c>, 0 occurrences).
/// </summary>
public static partial class GrammarFormAdditionRules
{
    public const int MaxSource = 300;
    public const int MaxForm = 100;
    public const int MaxCode = 30;

    [GeneratedRegex(@"^[123][mfcb][sp]$")]
    private static partial Regex HebrewSuffix();

    /// <summary>Checks an addition for <paramref name="group"/>; returns the candidate, or null with a German <paramref name="error"/>.</summary>
    public static GrammarFormAdditionCandidate? Check(LemmaGroupInfo group, string? strongs, string? code, string? suffix, string? form, out string? error)
    {
        error = null;
        var hebrew = group.Language is LemmaLanguage.Hebrew or LemmaLanguage.Aramaic;

        var variant = string.IsNullOrWhiteSpace(strongs) ? group.Variants.Length == 1 ? group.Variants[0] : null : strongs.Trim();
        if (variant is null || !group.Variants.Contains(variant, StringComparer.Ordinal))
        {
            error = group.Variants.Length == 1
                ? $"Die Strong-Nummer gehört nicht zu {group.LemmaKey} ({group.Variants[0]})."
                : $"Bitte eine Strong-Variante von {group.LemmaKey} wählen: {string.Join(", ", group.Variants)}.";

            return null;
        }

        var trimmedCode = code?.Trim() ?? string.Empty;
        if (trimmedCode.Length == 0 || trimmedCode.Length > MaxCode)
        {
            error = "Der Code fehlt oder ist zu lang.";

            return null;
        }

        var keys = hebrew ? HebrewMorphologyDecoder.DecodeSegment(trimmedCode) : GreekMorphologyDecoder.Decode(trimmedCode);
        var paradigmGroup = keys.IsEmpty ? null : hebrew ? HebrewFormsBuilder.ParadigmGroupOf(keys) : ParadigmGroup.Of(keys);
        if (paradigmGroup is null || (hebrew && trimmedCode[0] == 'S'))
        {
            error = $"Der Code {trimmedCode} ist kein vollständiger {(hebrew ? "hebräischer" : "griechischer")} Formcode.";

            return null;
        }

        var partOfSpeech = LemmaGroupKey.GroupPartOfSpeech(trimmedCode, keys);
        if (!string.Equals(partOfSpeech, group.PartOfSpeech, StringComparison.Ordinal))
        {
            error = $"Der Code {trimmedCode} ({partOfSpeech}) passt nicht zur Wortart von {group.LemmaKey} ({group.PartOfSpeech}).";

            return null;
        }

        var trimmedSuffix = suffix?.Trim() ?? string.Empty;
        if (trimmedSuffix.Length > 0 && (!hebrew || !HebrewSuffix().IsMatch(trimmedSuffix)))
        {
            error = hebrew ? $"Das Suffix {trimmedSuffix} ist ungültig (z. B. 3ms)." : "Griechische Formen haben kein Suffix.";

            return null;
        }

        var text = (form ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);
        if (text.Length == 0 || text.Length > MaxForm || !IsLettersOf(text, hebrew))
        {
            error = hebrew ? "Die Form darf nur hebräische Buchstaben und Punktierung enthalten." : "Die Form darf nur griechische Buchstaben und Akzente enthalten.";

            return null;
        }

        var formKey = FormKeyNormalizer.Key(text, group.Language);

        // Hebrew rows show the key (no cantillation), as the rebuild does.
        var display = hebrew ? formKey : FormKeyNormalizer.Display(text);

        return new GrammarFormAdditionCandidate(variant, trimmedCode, trimmedSuffix, display, formKey, keys, paradigmGroup);
    }

    /// <summary>
    /// Every character is a letter, mark or accent of the language: Greek and Greek Extended plus combining diacritics and the elision apostrophes,
    /// or Hebrew letters, points and accents (no maqaf, paseq, sof pasuq or other punctuation). No spaces, digits or Latin letters.
    /// </summary>
    public static bool IsLettersOf(string text, bool hebrew)
    {
        var hasLetter = false;
        foreach (var c in text)
        {
            var category = char.GetUnicodeCategory(c);
            if (category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.OtherLetter)
            {
                hasLetter = true;
            }

            var ok = hebrew
                ? c is >= '֑' and <= 'ׇ' or >= 'א' and <= 'ת' or >= 'יִ' and <= 'ﭏ'
                  && category is not (UnicodeCategory.DashPunctuation or UnicodeCategory.OtherPunctuation)
                : c is >= 'Ͱ' and <= 'Ͽ' or >= 'ἀ' and <= '῿' or >= '̀' and <= 'ͯ' or '’' or 'ʼ'
                  && category is not (UnicodeCategory.OtherPunctuation or UnicodeCategory.OtherNumber);
            if (!ok)
            {
                return false;
            }
        }

        return hasLetter;
    }

    /// <summary>The <c>LemmaForms</c> row of a stored addition (<c>Corpus = added</c>, confirmed, 0 occurrences), or null when its code no longer decodes.</summary>
    public static LemmaFormRow? ToRow(GrammarFormAddition addition, string language)
    {
        var hebrew = language is LemmaLanguage.Hebrew or LemmaLanguage.Aramaic;
        var keys = hebrew ? HebrewMorphologyDecoder.DecodeSegment(addition.Code) : GreekMorphologyDecoder.Decode(addition.Code);
        var paradigmGroup = keys.IsEmpty ? null : hebrew ? HebrewFormsBuilder.ParadigmGroupOf(keys) : ParadigmGroup.Of(keys);
        if (paradigmGroup is null)
        {
            return null;
        }

        return new LemmaFormRow(addition.LemmaKey, addition.Strongs, LemmaFormCorpus.Added, LemmaFormStatus.Confirmed, addition.Code, paradigmGroup, keys,
            addition.Suffix.Length == 0 ? null : addition.Suffix, addition.Form, addition.FormKey, [], 0);
    }

    /// <summary>"belegt (1 Stelle)" / "belegt (3 Stellen)".</summary>
    public static string AttestedMessage(int occurrences) => occurrences == 1 ? "belegt (1 Stelle)" : $"belegt ({occurrences} Stellen)";
}
