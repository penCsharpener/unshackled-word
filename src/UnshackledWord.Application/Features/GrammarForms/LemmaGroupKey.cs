using System.Globalization;
using System.Text;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>Language codes of <c>LemmaFormGroups."Language"</c>.</summary>
public static class LemmaLanguage
{
    public const string Greek = "grc";
    public const string Hebrew = "hbo";
    public const string Aramaic = "arc";
}

/// <summary>
/// The identity of a paradigm (roadmap 0037, 02-decisions.md): STEP meaning variants with the same base number, the same lemma text and the
/// same part of speech form one group (H6965B, H6965H, H6965I … of קוּם are one verb). The string <c>LemmaKey</c> is base number + lemma
/// (<c>G3089 λύω</c>); only when one base number and lemma occur with more than one part of speech, the less frequent ones get the part of
/// speech appended (<c>G2453 Ἰουδαῖος (adjective)</c>), see <see cref="AssignLemmaKeys"/>.
/// </summary>
public readonly record struct LemmaGroupKey(string BaseStrongs, string Lemma, string PartOfSpeech)
{
    /// <summary>Null when <paramref name="strongs"/> is no Strong's number or <paramref name="lemma"/> or <paramref name="partOfSpeech"/> is empty.</summary>
    public static LemmaGroupKey? Create(string? strongs, string? lemma, string? partOfSpeech)
    {
        var baseStrongs = BaseOf(strongs);
        var text = lemma?.Trim().Normalize(NormalizationForm.FormC);
        if (baseStrongs is null || string.IsNullOrEmpty(text) || string.IsNullOrEmpty(partOfSpeech))
        {
            return null;
        }

        return new LemmaGroupKey(baseStrongs, text, partOfSpeech);
    }

    /// <summary>
    /// The base number of a disambiguated Strong's number, four digits at least: <c>G3089</c> → <c>G3089</c>, <c>H6965B</c> → <c>H6965</c>,
    /// <c>G18</c> → <c>G0018</c>. Null for anything that is not G/H + digits + optional letters.
    /// </summary>
    public static string? BaseOf(string? strongs)
    {
        if (string.IsNullOrWhiteSpace(strongs))
        {
            return null;
        }

        var value = strongs.Trim();
        var prefix = char.ToUpperInvariant(value[0]);
        if (prefix is not ('G' or 'H'))
        {
            return null;
        }

        var end = 1;
        while (end < value.Length && char.IsAsciiDigit(value[end]))
        {
            end++;
        }

        if (end == 1 || end - 1 > 5 || !value[end..].All(char.IsAsciiLetter))
        {
            return null;
        }

        var number = int.Parse(value.AsSpan(1, end - 1), CultureInfo.InvariantCulture);
        return number == 0 ? null : $"{prefix}{number.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0')}";
    }

    /// <summary>
    /// The part of speech a word contributes to its group. Indeclinable nominal codes (<c>N-PRI</c>, <c>N-LI</c>, <c>A-NUI</c>) decode to
    /// <c>nounProper</c>/<c>indeclinable</c> but belong to the noun or adjective whose code head they carry, so δύο (A-NUI) and its declined forms
    /// stay one adjective. Null when the keys have no part of speech.
    /// </summary>
    public static string? GroupPartOfSpeech(string code, MorphologyKeys keys)
    {
        if (keys.PartOfSpeech is not (MorphologyKey.Indeclinable or MorphologyKey.NounProper))
        {
            return keys.PartOfSpeech;
        }

        return code.TrimStart() switch
        {
            ['N', '-', ..] => MorphologyKey.Noun,
            ['A', '-', ..] => MorphologyKey.Adjective,
            _ => keys.PartOfSpeech,
        };
    }

    /// <summary>
    /// The <c>LemmaKey</c> of every group: per base number + lemma the part of speech with the most occurrences gets the plain key, the others
    /// <c>"… (partOfSpeech)"</c>. Ties go to the ordinal first part of speech, so the keys are stable as long as the counts are.
    /// </summary>
    public static IReadOnlyDictionary<LemmaGroupKey, string> AssignLemmaKeys(IEnumerable<KeyValuePair<LemmaGroupKey, int>> occurrences)
    {
        var result = new Dictionary<LemmaGroupKey, string>();
        foreach (var sameLemma in occurrences.GroupBy(o => (o.Key.BaseStrongs, o.Key.Lemma)))
        {
            var ranked = sameLemma
                .GroupBy(o => o.Key)
                .Select(g => (Key: g.Key, Count: g.Sum(o => o.Value)))
                .OrderByDescending(g => g.Count)
                .ThenBy(g => g.Key.PartOfSpeech, StringComparer.Ordinal)
                .ToList();

            for (var i = 0; i < ranked.Count; i++)
            {
                result[ranked[i].Key] = ranked[i].Key.Format(qualified: i > 0);
            }
        }

        return result;
    }

    /// <summary><c>G3089 λύω</c>, qualified <c>G2453 Ἰουδαῖος (adjective)</c>.</summary>
    public string Format(bool qualified = false) => qualified ? $"{BaseStrongs} {Lemma} ({PartOfSpeech})" : $"{BaseStrongs} {Lemma}";
}
