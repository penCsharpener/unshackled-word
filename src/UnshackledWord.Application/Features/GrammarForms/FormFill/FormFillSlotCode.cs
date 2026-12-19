using System.Text.RegularExpressions;

namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

/// <summary>
/// The code a table cell stands for (roadmap 0037.11, pure): the C# port of <c>cellCode</c> in <c>src/lib/grammar/additionCode.ts</c>, from the table id, row key and column
/// key of <see cref="Layout.ParadigmLayoutBuilder"/>. Null for cells that are not one verb form (nominal and suffixed tables, deponent voices).
/// </summary>
public static partial class FormFillSlotCode
{
    private static readonly Dictionary<string, string> Tense = new()
    {
        ["present"] = "P", ["imperfect"] = "I", ["future"] = "F", ["aorist"] = "A", ["perfect"] = "R", ["pluperfect"] = "L",
    };

    private static readonly Dictionary<string, string> Voice = new() { ["active"] = "A", ["middle"] = "M", ["passive"] = "P" };
    private static readonly Dictionary<string, string> Mood = new() { ["indicative"] = "I", ["subjunctive"] = "S", ["optative"] = "O" };
    private static readonly Dictionary<string, string> Person = new() { ["first"] = "1", ["second"] = "2", ["third"] = "3" };
    private static readonly Dictionary<string, string> Number = new() { ["singular"] = "S", ["plural"] = "P" };
    private static readonly Dictionary<string, string> Case = new() { ["nominative"] = "N", ["genitive"] = "G", ["dative"] = "D", ["accusative"] = "A", ["vocative"] = "V" };
    private static readonly Dictionary<string, string> Gender = new() { ["masculine"] = "M", ["feminine"] = "F", ["neuter"] = "N" };

    private static readonly Dictionary<string, string> HebrewStem = new()
    {
        ["qal"] = "q", ["niphal"] = "N", ["piel"] = "p", ["pual"] = "P", ["hiphil"] = "h", ["hophal"] = "H", ["hithpael"] = "t",
    };

    private static readonly Dictionary<string, string> HebrewForm = new()
    {
        ["perfect"] = "p", ["imperfect"] = "i", ["sequentialImperfect"] = "w", ["sequentialPerfect"] = "q", ["cohortative"] = "h", ["jussive"] = "j", ["imperative"] = "v",
        ["infinitiveConstruct"] = "c", ["infinitiveAbsolute"] = "a", ["participleActive"] = "r", ["participlePassive"] = "s",
    };

    [GeneratedRegex(@"^V-([PIFARL])([AMP])(?:([ISOM])-([123])([SP])|(N)|(P)-([NGDAV])([SP])([MFN]))$")]
    private static partial Regex GreekShape();

    [GeneratedRegex(@"^V([qNpPhHt])(?:([piwqhjv])([123])([mfc])([sp])|([ca])\6?|([rs])([mf])([sp])[ac])$")]
    private static partial Regex HebrewShape();

    [GeneratedRegex(@"^[123][mfc][sp]$")]
    private static partial Regex HebrewFiniteRow();

    [GeneratedRegex(@"^[mf][sp]$")]
    private static partial Regex HebrewParticipleColumn();

    public static string? CellCode(string tableId, string rowKey, string columnKey, bool hebrew)
    {
        var table = tableId.Split('.');
        var section = table[0];
        var a = table.Length > 1 ? table[1] : null;
        var b = table.Length > 2 ? table[2] : null;
        var row = rowKey.Split('.');
        var r1 = row[0];
        var r2 = row.Length > 1 ? row[1] : null;
        var column = columnKey.Split('.');
        var c1 = column[0];
        var c2 = column.Length > 1 ? column[1] : null;

        if (hebrew)
        {
            if (a is null || !HebrewStem.TryGetValue(a, out var stem))
            {
                return null;
            }

            switch (section)
            {
                case "finite":
                    if (!HebrewForm.TryGetValue(columnKey, out var form) || !"piwqhjv".Contains(form) || !HebrewFiniteRow().IsMatch(rowKey))
                    {
                        return null;
                    }

                    return Checked($"V{stem}{form}{rowKey}", HebrewShape(), hebrew: true);
                case "infinitive":
                    return HebrewForm.TryGetValue(rowKey, out var inf) && inf is "c" or "a" ? Checked($"V{stem}{inf}{inf}", HebrewShape(), hebrew: true) : null;
                case "participle":
                    if (!HebrewForm.TryGetValue(rowKey, out var part) || part is not ("r" or "s") || !HebrewParticipleColumn().IsMatch(columnKey))
                    {
                        return null;
                    }

                    return Checked($"V{stem}{part}{columnKey}a", HebrewShape(), hebrew: true);
                default:
                    return null;
            }
        }

        return section switch
        {
            "finite" => Greek(Letter(Tense, columnKey), Letter(Voice, b), Letter(Mood, a), Letter(Person, r1), Letter(Number, r2)),
            "imperative" => Greek(Letter(Tense, columnKey), Letter(Voice, a), "M", Letter(Person, r1), Letter(Number, r2)),
            "infinitive" => Letter(Tense, columnKey) is { Length: > 0 } t && Letter(Voice, rowKey) is { Length: > 0 } v ? Checked($"V-{t}{v}N", GreekShape(), hebrew: false) : null,
            "participle" => Letter(Tense, a) is { Length: > 0 } pt && Letter(Voice, b) is { Length: > 0 } pv
                && Letter(Case, rowKey) is { Length: > 0 } pc && Letter(Number, c1) is { Length: > 0 } pn && Letter(Gender, c2) is { Length: > 0 } pg
                    ? Checked($"V-{pt}{pv}P-{pc}{pn}{pg}", GreekShape(), hebrew: false)
                    : null,
            _ => null,
        };
    }

    private static string? Greek(string tense, string voice, string mood, string person, string number)
    {
        if (tense.Length == 0 || voice.Length == 0 || mood.Length == 0 || person.Length == 0 || number.Length == 0)
        {
            return null;
        }

        // an imperative has no first person (the shape regex accepts M-1, the TS parseCode refuses it)
        if (mood == "M" && person == "1")
        {
            return null;
        }

        return Checked($"V-{tense}{voice}{mood}-{person}{number}", GreekShape(), hebrew: false);
    }

    private static string Letter(Dictionary<string, string> letters, string? key) => key is not null && letters.TryGetValue(key, out var letter) ? letter : string.Empty;

    private static string? Checked(string code, Regex shape, bool hebrew)
    {
        var match = shape.Match(code);
        if (!match.Success)
        {
            return null;
        }

        // an imperative needs the second or third person, the Hebrew imperative the second (as parseCode)
        if (hebrew && match.Groups[2].Value == "v" && match.Groups[3].Value != "2")
        {
            return null;
        }

        return code;
    }
}
