using System.Text.RegularExpressions;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>A source word as the rules see it: its root Strong's keys and its grammar code.</summary>
public sealed record ColorGrammar(bool Hebrew, IReadOnlyList<string> Roots, string Grammar);

/// <summary>What a rule names.</summary>
public sealed record ColorRuleDefinition(IReadOnlyList<string> Keys, IReadOnlyList<string> ExcludedKeys, IReadOnlyList<string> WordClasses);

/// <summary>Why a rule hits a word: it names the Strong's key, or a word class. A key wins among the rules.</summary>
public enum ColorRuleHit
{
    None,
    ByKey,
    ByClass,
}

/// <summary>Which source words a rule hits and which German words it colours (roadmap 0044.8, 04-model.md "Bulk tags"), pure.</summary>
public static partial class ColorRuleMatcher
{
    /// <summary>
    /// Hebrew, Aramaic and Greek cardinals. A list, because the grammar code <c>Ac</c> also stands for "nach" or "zwischen" and misses numerals coded as
    /// nouns.
    /// </summary>
    public static readonly IReadOnlyList<string> CardinalKeys =
    [
        "H0259", "H0505G", "H0506", "H0702", "H0703", "H0705", "H2297", "H2298", "H2568", "H2572", "H3967", "H3969", "H6235", "H6236", "H6240", "H6242",
        "H6243", "H6249", "H7233", "H7239", "H7240", "H7651", "H7655", "H7657", "H7658", "H7969", "H7970", "H8083", "H8084", "H8147", "H8337", "H8346",
        "H8353", "H8361", "H8532", "H8533", "H8648", "H8672", "H8673",
        "G1176", "G1178", "G1180", "G1250", "G1367", "G1417", "G1427", "G1440", "G1501", "G1520", "G1540", "G1733", "G1767", "G1768", "G1803", "G1812",
        "G1835", "G2033", "G2035", "G3461", "G3463", "G3589", "G3638", "G4000", "G4001", "G4002", "G4004", "G5062", "G5064", "G5070", "G5071", "G5140",
        "G5144", "G5145", "G5153", "G5505", "G5507",
    ];

    /// <summary>The list of 04-model.md "Word classes and data".</summary>
    public static readonly IReadOnlyList<string> OrdinalKeys =
    [
        "H7223G", "H8145", "H7992", "H7243", "H2549", "H8345", "H7637", "H8066", "H8671", "H6224", "H7244", "H8523B", "H8578",
        "G4413G", "G1208", "G5154", "G5067", "G3991", "G1623", "G1442", "G3590", "G1766", "G1182", "G1734", "G1428", "G5065", "G4003",
    ];

    /// <summary>
    /// God, Lord, YHWH, Jah, Christ and Jesus: titles, which the classes of names leave out although STEP codes some of them as names ("Jah" and "Jesus" as
    /// persons, "El" of El-Berith as a place). Other people called Jesus (<c>G2424H</c> and on) stay in; every one can still be tagged by its number.
    /// </summary>
    public static readonly IReadOnlyList<string> Titles =
    [
        "H0430", "H0410", "H0433", "H0426", "G2316", "H0136", "H0113", "H4756", "G2962", "H3068", "H3069", "H3050", "G5547", "G2424G",
    ];

    /// <summary>German word kinds (STTS) a rule does not colour: article, conjunction, preposition, pronoun, particle.</summary>
    private static readonly string[] FunctionWordTags = ["ART", "KO", "APPR", "APZR", "PPOS", "PPER", "PRF", "PREL", "PTK"];

    public static bool IsHebrewKey(string key) => key.StartsWith('H');

    /// <summary><c>h259</c> → <c>H0259</c>; null when it is no Strong's key.</summary>
    public static string? NormalizeKey(string? key)
    {
        var match = KeyPattern().Match(key?.Trim().ToUpperInvariant() ?? string.Empty);

        return match.Success ? match.Groups[1].Value + match.Groups[2].Value.PadLeft(4, '0') + match.Groups[3].Value : null;
    }

    /// <summary>A key without a letter matches all letters.</summary>
    public static bool KeyMatches(string ruleKey, string wordKey)
    {
        if (ruleKey.Equals(wordKey, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !char.IsLetter(ruleKey[^1]) && wordKey.Length == ruleKey.Length + 1 && char.IsLetter(wordKey[^1])
            && wordKey.StartsWith(ruleKey, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The root keys of a STEP word: <c>H4397H_A</c> → <c>H4397H</c>, <c>H5104G, H6578</c> → both, <c>H9009/{H4397H}</c> → <c>H4397H</c> (without prefixes).
    /// </summary>
    public static IReadOnlyList<string> Roots(string? strongs)
    {
        if (string.IsNullOrWhiteSpace(strongs))
        {
            return [];
        }

        if (strongs.Contains('{'))
        {
            return BracedKey().Matches(strongs).Select(m => m.Groups[1].Value).ToList();
        }

        return strongs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => k.Split('_')[0])
            .ToList();
    }

    public static ColorRuleHit Match(ColorRuleDefinition rule, ColorGrammar word)
    {
        if (word.Roots.Count == 0 || Names(rule.ExcludedKeys, word.Roots))
        {
            return ColorRuleHit.None;
        }

        if (Names(rule.Keys, word.Roots))
        {
            return ColorRuleHit.ByKey;
        }

        return rule.WordClasses.Any(c => InClass(c, word)) ? ColorRuleHit.ByClass : ColorRuleHit.None;
    }

    public static bool InClass(string wordClass, ColorGrammar word) => wordClass switch
    {
        ColorWordClasses.Person => IsName(word, word.Hebrew ? HebrewPerson() : GreekPerson()),
        ColorWordClasses.Place => IsName(word, word.Hebrew ? HebrewPlace() : GreekPlace()),
        ColorWordClasses.People => IsName(word, word.Hebrew ? HebrewPeople() : GreekPeople()),
        ColorWordClasses.Cardinal => Names(CardinalKeys, word.Roots),
        ColorWordClasses.Ordinal => Names(OrdinalKeys, word.Roots),
        _ => false,
    };

    private static bool IsName(ColorGrammar word, Regex code) => code.IsMatch(word.Grammar) && !Names(Titles, word.Roots);

    /// <summary>
    /// Of the German words linked to one source word only the content words; all of them when nothing would remain. <paramref name="stts"/> is null for a word
    /// without morphology (only a revision has it), which counts as content word.
    /// </summary>
    public static IReadOnlyList<T> ContentWords<T>(IReadOnlyList<T> linked, Func<T, string?> stts)
    {
        var content = linked.Where(w => stts(w) is not { } tag || !FunctionWordTags.Any(f => tag.StartsWith(f, StringComparison.Ordinal))).ToList();

        return content.Count == 0 ? linked : content;
    }

    private static bool Names(IReadOnlyList<string> ruleKeys, IReadOnlyList<string> roots) =>
        ruleKeys.Any(key => roots.Any(root => KeyMatches(key, root)));

    [GeneratedRegex("^([HG])([0-9]{1,5})([A-Z]?)$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"\{([HG][0-9]+[A-Za-z]?)")]
    private static partial Regex BracedKey();

    [GeneratedRegex("Np[mf]")]
    private static partial Regex HebrewPerson();

    [GeneratedRegex("Npl")]
    private static partial Regex HebrewPlace();

    [GeneratedRegex("Ng")]
    private static partial Regex HebrewPeople();

    [GeneratedRegex("^[NA]-[A-Z0-9]+-P$")]
    private static partial Regex GreekPerson();

    [GeneratedRegex("^[NA]-[A-Z0-9]+-L$")]
    private static partial Regex GreekPlace();

    [GeneratedRegex("^[NA]-[A-Z0-9]+-(PG|LG)$")]
    private static partial Regex GreekPeople();
}
