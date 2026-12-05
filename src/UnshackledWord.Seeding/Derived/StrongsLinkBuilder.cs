using System.Text;
using System.Text.RegularExpressions;

namespace UnshackledWord.Seeding.Derived;

/// <summary>One <c>StepStrongsLexicon</c> entry as far as the link builder needs it (<see cref="LanguageId"/>: 0 Hebrew, 1 Aramaic, 2 Greek).</summary>
public sealed record StrongsLexiconRow(int Id, int LanguageId, int Number, string? Extra, string OriginalWord, string OriginalWordNoDiacritics, string? Lexicon);

/// <summary>A Greek entry and a Hebrew/Aramaic entry of the same word; <see cref="Source"/> is one of <see cref="StrongsLinkBuilder"/>'s source constants.</summary>
public sealed record StrongsLink(int GreekLexiconId, int HebrewLexiconId, string Source);

/// <summary>
/// Reads the pairs "same word in Greek and Hebrew" (Sodom G4670 = H5467) out of the STEP lexicon text; no structured field carries them. Pure, so the
/// rules are testable without a database. Two readings, merged per pair:
/// <list type="bullet">
/// <item><b>hebrew-text</b>: the Hebrew entry ends its gloss with <c>Also named: &lt;i&gt;Sodoma&lt;/i&gt; (Σόδομα "Sodom" G4670)</c>. Every <c>G####</c> in that
/// segment (up to the next line break tag) names a Greek entry; an optional letter after the number (<c>G0039A</c>) selects the entry with that <c>Extra</c>, a bare
/// number takes the entries without <c>Extra</c>, or all of them when every entry has one.</item>
/// <item><b>greek-text</b>: the Greek entry (Abbott-Smith) names the Hebrew word in its head line (before the first line break tag), <c>(Heb. סְדֹם)</c>. The word is matched by spelling:
/// by its consonants, narrowed by the vowel points when several Hebrew entries share the consonants; a pair is kept only when exactly one entry is left, an
/// ambiguous spelling is skipped (the other reading may still cover it).</item>
/// </list>
/// </summary>
public static partial class StrongsLinkBuilder
{
    public const string HebrewText = "hebrew-text";
    public const string GreekText = "greek-text";
    public const string Both = "both";

    private const int GreekLanguageId = 2;

    [GeneratedRegex(@"Also named:(?<segment>.*?)(?:<[Bb][Rr]|$)", RegexOptions.Singleline)]
    private static partial Regex AlsoNamedPattern();

    [GeneratedRegex(@"\bG(?<number>\d{1,5})(?<extra>[A-Za-z])?\b")]
    private static partial Regex GreekRefPattern();

    [GeneratedRegex(@"^.*?(?=<[Bb][Rr]|$)", RegexOptions.Singleline)]
    private static partial Regex HeadLinePattern();

    [GeneratedRegex(@"\(Heb\.\s+(?<word>[֐-׿]+)")]
    private static partial Regex HebrewMentionPattern();

    public static List<StrongsLink> Build(IReadOnlyList<StrongsLexiconRow> rows)
    {
        var greekByNumber = rows.Where(r => r.LanguageId == GreekLanguageId).ToLookup(r => r.Number);
        var hebrewByConsonants = rows.Where(r => r.LanguageId != GreekLanguageId).ToLookup(r => Consonants(r.OriginalWordNoDiacritics));
        var found = new Dictionary<(int Greek, int Hebrew), string>();

        foreach (var row in rows.Where(r => r.LanguageId != GreekLanguageId && r.Lexicon is not null))
        {
            foreach (var greek in GreekTargets(row.Lexicon!, greekByNumber))
            {
                Add(found, greek.Id, row.Id, HebrewText);
            }
        }

        foreach (var row in rows.Where(r => r.LanguageId == GreekLanguageId && r.Lexicon is not null))
        {
            var hebrew = HebrewTarget(row.Lexicon!, hebrewByConsonants);
            if (hebrew is not null)
            {
                Add(found, row.Id, hebrew.Id, GreekText);
            }
        }

        return [.. found.OrderBy(f => f.Key.Greek).ThenBy(f => f.Key.Hebrew).Select(f => new StrongsLink(f.Key.Greek, f.Key.Hebrew, f.Value))];
    }

    /// <summary>The Greek entries named by the "Also named:" segment of a Hebrew entry's text.</summary>
    public static IEnumerable<StrongsLexiconRow> GreekTargets(string lexicon, ILookup<int, StrongsLexiconRow> greekByNumber)
    {
        var segment = AlsoNamedPattern().Match(lexicon);
        if (!segment.Success)
        {
            yield break;
        }

        foreach (Match reference in GreekRefPattern().Matches(segment.Groups["segment"].Value))
        {
            var candidates = greekByNumber[int.Parse(reference.Groups["number"].Value)].ToList();
            var extra = reference.Groups["extra"].Value;
            var picked = extra.Length > 0
                ? candidates.Where(c => string.Equals(c.Extra, extra, StringComparison.OrdinalIgnoreCase)).ToList()
                : candidates.Where(c => string.IsNullOrEmpty(c.Extra)).ToList();
            foreach (var target in picked.Count > 0 ? picked : candidates)
            {
                yield return target;
            }
        }
    }

    /// <summary>The one Hebrew/Aramaic entry whose spelling the Greek entry's first "(Heb. …)" names; null when there is none or it is ambiguous.</summary>
    public static StrongsLexiconRow? HebrewTarget(string lexicon, ILookup<string, StrongsLexiconRow> hebrewByConsonants)
    {
        // only the head line (up to the first line break tag): later "(Heb. …)" belong to a sense or an idiom ("τ. οὐρανῶν", "ἡ β." = malkut), not to the word
        var head = HeadLinePattern().Match(lexicon).Value;
        var mention = HebrewMentionPattern().Match(head);
        if (!mention.Success)
        {
            return null;
        }

        var word = mention.Groups["word"].Value;
        var candidates = hebrewByConsonants[Consonants(word)].ToList();
        if (candidates.Count > 1)
        {
            var pointed = Pointed(word);
            candidates = [.. candidates.Where(c => Pointed(c.OriginalWord) == pointed)];
        }

        return candidates.Count == 1 ? candidates[0] : null;
    }

    /// <summary>The Hebrew letters only (U+05D0 to U+05EA): drops points, cantillation, maqaf and anything else.</summary>
    public static string Consonants(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is >= 'א' and <= 'ת')
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>Letters and vowel points in canonical order, without cantillation marks (U+0591 to U+05AF) and the maqaf.</summary>
    private static string Pointed(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC))
        {
            if (c is >= 'ְ' and <= 'ת' && c != '־')
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static void Add(Dictionary<(int Greek, int Hebrew), string> found, int greekId, int hebrewId, string source)
    {
        var key = (greekId, hebrewId);
        found[key] = found.TryGetValue(key, out var existing) && existing != source ? Both : source;
    }
}
