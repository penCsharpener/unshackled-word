using System.Text.RegularExpressions;

namespace UnshackledWord.Seeding.StepBible.LexiconParser;

/// <summary>The Strong's number of a sub-line, for the kinds of sub-line that are a form of the name itself.</summary>
public static partial class NameForms
{
    // left out: "Name combined" and friends (the numbers of two words), "Group" and "Form (…)" (derived words), "Mentioned" (unnamed)
    private static readonly string[] Included = ["– Named", "– Greek", "– Spelled\t", "– Aramaic\t", "– (same form", "– (same ref"];

    public static string? StrongsOf(string[] parts)
    {
        var kind = parts[0].TrimEnd() + "\t";
        if (parts.Length < 3 || !Included.Any(kind.StartsWith))
        {
            return null;
        }

        var strongs = parts[2].Split('«')[0].Trim();
        return StrongsNumber().IsMatch(strongs) ? strongs : null;
    }

    [GeneratedRegex("^[HG][0-9]{4,5}[A-Za-z]?$")]
    private static partial Regex StrongsNumber();
}
