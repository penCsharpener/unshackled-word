using System.Text.Json;
using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.Composition;

namespace UnshackledWord.Seeding.OpenScriptures;

/// <summary>The entries of one dictionary file and the keys it could not use (bad key, no lemma, duplicate after normalising).</summary>
public sealed record StrongsDictionaryParseResult(IReadOnlyList<StrongsDictionaryEntry> Entries, IReadOnlyList<string> Rejected);

/// <summary>
/// Reads the Open Scriptures Strong's dictionary files (roadmap 0034.5): a JS header comment, <c>var strongsGreekDictionary = {…};</c> and possibly a
/// <c>module.exports</c> line. The object between the first <c>{</c> after <c>var … =</c> and the last <c>}</c> is plain JSON. Keys are normalised like
/// <c>StepStrongsLexicon.StrongsKey</c> (<c>G71</c> becomes <c>G0071</c>, <c>H05467</c> becomes <c>H5467</c>); the Hebrew transliteration field is <c>xlit</c>,
/// the Greek one <c>translit</c>. Pure: no I/O.
/// </summary>
public static partial class StrongsDictionaryParser
{
    [GeneratedRegex(@"^[ \t]*var[ \t]+\w+[ \t]*=[ \t]*\{", RegexOptions.Multiline)]
    private static partial Regex VarStart();

    [GeneratedRegex(@"^([GH])0*([0-9]+)([A-Za-z]?)$", RegexOptions.IgnoreCase)]
    private static partial Regex KeyPattern();

    /// <summary>Normalises a Strong's key (<c>G71</c>, <c>H05467</c>, <c>H1254a</c>) to the lexicon form; null when it is not one.</summary>
    public static string? NormalizeKey(string? raw)
    {
        if (raw is null)
        {
            return null;
        }

        var match = KeyPattern().Match(raw.Trim());
        if (!match.Success)
        {
            return null;
        }

        var digits = match.Groups[2].Value.PadLeft(4, '0');

        return digits.Length > 5 ? null : $"{match.Groups[1].Value.ToUpperInvariant()}{digits}{match.Groups[3].Value}";
    }

    public static StrongsDictionaryParseResult Parse(string script)
    {
        var start = VarStart().Match(script);
        var end = script.LastIndexOf('}');
        if (!start.Success || end < start.Index + start.Length - 1)
        {
            throw new FormatException("The file has no 'var … = { … }' dictionary object.");
        }

        var open = start.Index + start.Length - 1;
        using var document = JsonDocument.Parse(script[open..(end + 1)]);

        var entries = new List<StrongsDictionaryEntry>();
        var rejected = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            var key = NormalizeKey(property.Name);
            var lemma = property.Value.ValueKind == JsonValueKind.Object ? Text(property.Value, "lemma") : null;
            if (key is null || lemma is null || !seen.Add(key))
            {
                rejected.Add(property.Name);

                continue;
            }

            var value = property.Value;
            entries.Add(new StrongsDictionaryEntry(key, lemma, Text(value, "translit") ?? Text(value, "xlit"), Text(value, "derivation"), Text(value, "strongs_def"), Text(value, "kjv_def")));
        }

        return new StrongsDictionaryParseResult(entries, rejected);
    }

    private static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()?.Trim();

        return string.IsNullOrEmpty(text) ? null : text;
    }
}
