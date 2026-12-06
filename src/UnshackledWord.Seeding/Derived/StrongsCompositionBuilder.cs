using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.Vocab;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Vocab;

namespace UnshackledWord.Seeding.Derived;

/// <summary>One <c>StepStrongsLexicon</c> entry as far as the composition builder needs it; <see cref="Key"/> is the generated <c>StrongsKey</c> (<c>G1521</c>, <c>H1254A</c>).</summary>
public sealed record CompositionLexiconRow(int Id, string Key, int LanguageId, int Number, string? Extra, string OriginalWord, string OriginalWordNoDiacritics, string? Gloss, string? Lexicon);

/// <summary>One link of a composition set; status is always confirmed and the source <c>text-parse</c>. <see cref="Origin"/> says which text produced it.</summary>
public sealed record CompositionLinkResult(string ParentKey, string? ComponentKey, string? ComponentForm, string Kind, short Position, bool Hedged, string Origin)
{
    public string Status => StrongsComposition.Confirmed;

    public string Source => StrongsComposition.SourceTextParse;
}

/// <summary>A check row (<c>links</c>, <c>primitive</c> or <c>foreign</c>), confirmed, source <c>text-parse</c>.</summary>
public sealed record CompositionCheckResult(string Key, string Outcome, string Origin)
{
    public string Status => StrongsComposition.Confirmed;

    public string Source => StrongsComposition.SourceTextParse;
}

/// <summary>A Greek key and a Hebrew/Aramaic key that are the same word (<c>of Hebrew origin (H05467)</c>); feeds <c>StrongsGreekHebrewLinks</c> (source <c>strongs-dict</c>).</summary>
public sealed record CompositionLanguagePair(string GreekKey, string HebrewKey);

/// <summary>An entry the builder did not write for <see cref="Reason"/> (<c>ambiguous</c>, <c>unmapped</c>, <c>unparsed</c>, <c>partial</c>, <c>open</c>); <see cref="Detail"/> is the phrase or the candidates.</summary>
public sealed record CompositionSkipped(string Key, string Origin, string Reason, string Detail);

/// <summary>Source 1 and source 2 disagree on the components of a key; source 1 wins.</summary>
public sealed record CompositionDisagreement(string Key, string DictionaryComponents, string AbbottSmithComponents);

/// <summary>Counts and examples for the dry-run diff of 0034.7. Phrase counts are keyed by the normalised phrase type (<c>from</c>, <c>from [compound]</c>, <c>primitive</c>, ...).</summary>
public sealed class StrongsCompositionReport
{
    public Dictionary<string, int> PhraseCounts { get; } = new(StringComparer.Ordinal);

    /// <summary>Keys with a result per origin.</summary>
    public Dictionary<string, int> KeysByOrigin { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, int> LinksByKind { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, int> ChecksByOutcome { get; } = new(StringComparer.Ordinal);

    /// <summary>Skipped entries per reason.</summary>
    public Dictionary<string, int> SkippedByReason { get; } = new(StringComparer.Ordinal);

    public int Ambiguous => SkippedByReason.GetValueOrDefault(StrongsCompositionBuilder.ReasonAmbiguous);

    public int Unmapped => SkippedByReason.GetValueOrDefault(StrongsCompositionBuilder.ReasonUnmapped);

    public List<CompositionSkipped> Skipped { get; } = [];

    public List<CompositionDisagreement> Disagreements { get; } = [];

    internal void Count(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;

    internal void Skip(string key, string origin, string reason, string detail)
    {
        Count(SkippedByReason, reason);
        Skipped.Add(new CompositionSkipped(key, origin, reason, detail));
    }
}

public sealed record StrongsCompositionResult(
    IReadOnlyList<CompositionLinkResult> Links,
    IReadOnlyList<CompositionCheckResult> Checks,
    IReadOnlyList<CompositionLanguagePair> Pairs,
    StrongsCompositionReport Report);

/// <summary>
/// Pure builder of the text pre-fill of roadmap 0034 (05-text-parse.md): Strong's derivation phrases first (Open Scriptures dictionary), then, for Greek
/// entries without a result, the Abbott-Smith text (a parenthesised derivation segment, a hyphenated head word). Plain Strong's numbers become STEP keys by the
/// five-step rule; an ambiguous number is skipped and counted, never guessed. No database, no I/O.
/// </summary>
public static partial class StrongsCompositionBuilder
{
    public const string OriginDictionary = "strongs-dict";
    public const string OriginAbbottParen = "abbott-smith-paren";
    public const string OriginAbbottHyphen = "abbott-smith-hyphen";

    public const string ReasonAmbiguous = "ambiguous";
    public const string ReasonUnmapped = "unmapped";
    public const string ReasonUnparsed = "unparsed";
    public const string ReasonPartial = "partial";
    public const string ReasonOpen = "open";

    private const int GreekLanguageId = 2;
    private const string PrivativeForm = "ἀ-";

    /// <summary>Normalised prefix (no hyphen) to its key or, for a form without an entry, its written form. <c>αν</c> is deliberately absent: ἀν- is privative before a vowel but ἀνά elided, so it is ambiguous.</summary>
    private static readonly Dictionary<string, (string? Key, string? Form)> ExtraPrefixes = new(StringComparer.Ordinal)
    {
        ["α"] = (null, PrivativeForm),
        ["ευ"] = ("G2095", null),
        ["δυσ"] = (null, "δυσ-"),
        ["αρχι"] = (null, "ἀρχι-"),
        ["ημι"] = (null, "ἡμι-"),
        ["νη"] = (null, "νη-"),
        ["αμφι"] = (null, "ἀμφί-"),
    };

    [GeneratedRegex(@"\b([GH])0*(\d+)\b", RegexOptions.None)]
    private static partial Regex RefPattern();

    [GeneratedRegex(@"\G\s*\([^()]*\)")]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"^(?:probably|perhaps|apparently|possibly)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex HedgePattern();

    [GeneratedRegex(@"^\((?:Aramaic|Chaldee)\)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex AramaicPattern();

    [GeneratedRegex(@"^(?:plural\s+)?of\s+(?!uncertain)(?<lang>[A-Za-z]+(?:\s+or\s+[A-Za-z]+)?)\s+(?:origin|derivation)\b(?<rest>.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex OriginPattern();

    [GeneratedRegex(@"^\s*\(\s*([GH])0*(\d+)\s*\)\s*$")]
    private static partial Regex BareRefPattern();

    [GeneratedRegex(@"^(?:an?\s+)?(?:primitive|primary)\s+(?:root|word|verb|particle|preposition|adverb|conjunction|noun|numeral)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PrimitivePattern();

    [GeneratedRegex(@"\b(?:akin|corresponding|compare|like)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RelatedPattern();

    [GeneratedRegex(@"^[,\s]*and\b", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingAndPattern();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakPattern();

    [GeneratedRegex(@"^\s*\((?<inner>[^()]*)\)\s*[,;.]?\s*$", RegexOptions.Singleline)]
    private static partial Regex ParenthesisSegmentPattern();

    // words that may stand in front of the first number (relation) or between two numbers (connectors); anything else is not understood
    private static readonly HashSet<string> RelationWords = new(StringComparer.Ordinal)
    {
        "from", "of", "adverb", "middle", "voice", "passive", "active", "participle", "feminine", "plural", "neuter", "patronymically", "patronymic", "patrial",
        "intensive", "a", "an", "the", "base", "derivative", "compound", "comparative", "presumed", "alternate", "obsolete", "prolonged", "root", "and", "also",
        "diminutive", "masculine", "singular", "contracted", "for", "form", "variation", "variant", "same", "as", "causative", "reflexive", "superlative",
        "another", "orthographical", "shortened", "collateral", "fuller", "stronger", "strengthened", "contraction", "abridged", "identical", "with", "by",
        "dual", "denominative", "ordinal", "prolongation", "reduplication", "reduplicated", "irregular", "properly", "remotely", "multiple", "multiplicative",
    };

    /// <summary>Relation phrases that say "this is the same word in another shape" (not a formation): <c>variantOf</c>.</summary>
    private static readonly HashSet<string> VariantPhrases = new(StringComparer.Ordinal)
    {
        "the same as", "a variation of", "a form of", "a variant of", "for", "a prolonged form of", "another form of", "another form for", "a variation for",
        "an orthographical variation for", "an orthographical variation of", "a shortened form of", "contracted for", "contracted from", "contraction for",
        "a contraction for", "a contraction from", "by contraction from", "a form for", "by variation for", "a collateral form of", "a fuller form of",
        "identical with", "abridged from", "a strengthened form of", "a stronger form of", "an intensive form of",
    };

    private static readonly HashSet<string> ConnectorWords = new(StringComparer.Ordinal)
    {
        "and", "the", "base", "of", "alternate", "a", "an", "derivative", "presumed", "compound", "comparative", "obsolete", "also", "from",
    };

    private sealed record Ref(char Letter, int Number, string? Word);

    private sealed record ParsedDerivation(string Phrase, string Type, bool Hedged, IReadOnlyList<Ref> Refs, string? Detail = null);

    private sealed record MapResult(IReadOnlyList<string> Keys, string? Failure, string Detail);

    private sealed class Index(IReadOnlyList<CompositionLexiconRow> rows)
    {
        public ILookup<(char Letter, int Number), CompositionLexiconRow> ByNumber { get; } = rows.ToLookup(r => (Letter(r), r.Number));

        public Dictionary<string, CompositionLexiconRow> ByKey { get; } = rows.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        public List<VocabRootLexiconLemma> GreekLemmas { get; } = rows
            .Where(r => r.LanguageId == GreekLanguageId)
            .SelectMany(r => Spellings(r).Select(s => new VocabRootLexiconLemma(r.Key, s, r.OriginalWord, false)))
            .ToList();
    }

    private static char Letter(CompositionLexiconRow row) => row.Key.Length > 0 ? row.Key[0] : (row.LanguageId == GreekLanguageId ? 'G' : 'H');

    /// <summary>The normalised spellings a row can be recognised by: the whole no-diacritics form and each comma separated part of the original word.</summary>
    private static IEnumerable<string> Spellings(CompositionLexiconRow row)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in new[] { row.OriginalWordNoDiacritics }.Concat(row.OriginalWord.Split(',')))
        {
            var normalized = VocabText.Normalize(candidate);
            if (normalized.Length > 0 && seen.Add(normalized))
            {
                yield return normalized;
            }
        }
    }

    public static StrongsCompositionResult Build(IReadOnlyList<CompositionLexiconRow> rows, IReadOnlyList<StrongsDictionaryEntry> dictionary)
    {
        var report = new StrongsCompositionReport();
        var index = new Index(rows);
        var links = new Dictionary<string, List<CompositionLinkResult>>(StringComparer.Ordinal);
        var checks = new Dictionary<string, CompositionCheckResult>(StringComparer.Ordinal);
        var pairs = new HashSet<CompositionLanguagePair>();
        var pendingSameAs = new List<(IReadOnlyList<string> Parents, IReadOnlyList<string> Targets, bool Hedged, string Key)>();

        foreach (var entry in dictionary)
        {
            ApplyDictionaryEntry(entry, index, report, links, checks, pairs, pendingSameAs);
        }

        ResolveSameAs(pendingSameAs, report, links);

        // source 2: Greek entries without a source-1 result (links or check); where both exist and differ, source 1 wins and the pair is listed
        foreach (var row in rows.Where(r => r.LanguageId == GreekLanguageId && !string.IsNullOrWhiteSpace(r.Lexicon)))
        {
            var produced = AbbottSmith(row, index, out var failure);
            var hasFirst = links.ContainsKey(row.Key) || checks.ContainsKey(row.Key);
            if (produced is null)
            {
                if (!hasFirst && failure is not null)
                {
                    report.Skip(row.Key, failure.Origin, failure.Reason, failure.Detail);
                }

                continue;
            }

            if (links.TryGetValue(row.Key, out var first))
            {
                var firstText = Describe(first);
                var secondText = Describe(produced);
                if (firstText != secondText)
                {
                    report.Disagreements.Add(new CompositionDisagreement(row.Key, firstText, secondText));
                }
            }
            else if (!hasFirst)
            {
                links[row.Key] = produced;
            }
        }

        var linkList = links.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => p.Value).ToList();
        var checkList = checks.Values.ToList();
        foreach (var key in links.Keys)
        {
            checkList.RemoveAll(c => c.Key == key);
            checkList.Add(new CompositionCheckResult(key, StrongsComposition.Links, links[key][0].Origin));
        }

        checkList = checkList.OrderBy(c => c.Key, StringComparer.Ordinal).ToList();

        foreach (var group in links.Values.GroupBy(l => l[0].Origin))
        {
            report.KeysByOrigin[group.Key] = group.Count();
        }

        foreach (var group in checkList.Where(c => c.Outcome != StrongsComposition.Links).GroupBy(c => c.Origin))
        {
            report.KeysByOrigin[group.Key] = report.KeysByOrigin.GetValueOrDefault(group.Key) + group.Count();
        }

        foreach (var link in linkList)
        {
            report.Count(report.LinksByKind, link.Kind);
        }

        foreach (var check in checkList)
        {
            report.Count(report.ChecksByOutcome, check.Outcome);
        }

        return new StrongsCompositionResult(linkList, checkList, pairs.OrderBy(p => p.GreekKey, StringComparer.Ordinal).ThenBy(p => p.HebrewKey, StringComparer.Ordinal).ToList(), report);
    }

    private static string Describe(IEnumerable<CompositionLinkResult> links) =>
        string.Join(" + ", links.OrderBy(l => l.Position).Select(l => l.ComponentKey ?? l.ComponentForm));

    // ---- source 1 ----

    private static void ApplyDictionaryEntry(
        StrongsDictionaryEntry entry,
        Index index,
        StrongsCompositionReport report,
        Dictionary<string, List<CompositionLinkResult>> links,
        Dictionary<string, CompositionCheckResult> checks,
        HashSet<CompositionLanguagePair> pairs,
        List<(IReadOnlyList<string> Parents, IReadOnlyList<string> Targets, bool Hedged, string Key)> pendingSameAs)
    {
        if (string.IsNullOrWhiteSpace(entry.Derivation))
        {
            return;
        }

        var parsed = Parse(entry.Derivation);
        report.Count(report.PhraseCounts, parsed.Phrase);
        var entryLetter = entry.Key[0];
        var entryNumber = int.Parse(entry.Key[1..], System.Globalization.CultureInfo.InvariantCulture);

        switch (parsed.Type)
        {
            case "none":
                return;
            case "unparsed":
            case "uncertain":
                report.Skip(entry.Key, OriginDictionary, ReasonUnparsed, entry.Derivation);

                return;
            case "partial":
                report.Skip(entry.Key, OriginDictionary, ReasonPartial, entry.Derivation);

                return;
        }

        if (parsed.Type == "borrowed" && parsed.Refs[0].Letter == entryLetter)
        {
            parsed = parsed with { Type = "foreign", Refs = [] };
        }
        else if (parsed.Refs.Any(r => r.Letter != entryLetter) && parsed.Type != "borrowed")
        {
            report.Skip(entry.Key, OriginDictionary, ReasonUnparsed, $"other language number in: {entry.Derivation}");

            return;
        }

        var parents = MapNumber(index, entryLetter, entryNumber, entry.Lemma, parentSide: true);
        if (parents.Failure is not null)
        {
            report.Skip(entry.Key, OriginDictionary, parents.Failure, parents.Detail);

            return;
        }

        if (parsed.Type is "primitive" or "foreign")
        {
            foreach (var key in parents.Keys)
            {
                checks[key] = new CompositionCheckResult(key, parsed.Type == "primitive" ? StrongsComposition.Primitive : StrongsComposition.Foreign, OriginDictionary);
            }

            return;
        }

        // components
        var components = new List<(string? Key, string? Form, Ref Source)>();
        foreach (var reference in parsed.Refs)
        {
            if (reference.Letter == 'G' && reference.Number == 1)
            {
                components.Add((null, PrivativeForm, reference));

                continue;
            }

            var mapped = MapNumber(index, reference.Letter, reference.Number, reference.Word, parentSide: false);
            if (mapped.Failure is not null)
            {
                report.Skip(entry.Key, OriginDictionary, mapped.Failure, $"{mapped.Detail} in: {entry.Derivation}");

                return;
            }

            components.Add((mapped.Keys[0], null, reference));
        }

        if (parsed.Type == "sameAs")
        {
            pendingSameAs.Add((parents.Keys, components.Where(c => c.Key is not null).Select(c => c.Key!).ToList(), parsed.Hedged, entry.Key));

            return;
        }

        foreach (var parent in parents.Keys)
        {
            if (components.Any(c => c.Key == parent))
            {
                report.Skip(entry.Key, OriginDictionary, ReasonUnparsed, $"self link in: {entry.Derivation}");

                continue;
            }

            links[parent] = BuildLinks(parent, parsed, components.Select(c => (c.Key, c.Form)).ToList(), OriginDictionary);

            if (parsed.Type == "borrowed")
            {
                var component = components[0].Key!;
                pairs.Add(parent[0] == 'G' ? new CompositionLanguagePair(parent, component) : new CompositionLanguagePair(component, parent));
            }
        }
    }

    private static void ResolveSameAs(
        List<(IReadOnlyList<string> Parents, IReadOnlyList<string> Targets, bool Hedged, string Key)> pending,
        StrongsCompositionReport report,
        Dictionary<string, List<CompositionLinkResult>> links)
    {
        // the target itself may be a "same as" entry: run until nothing more resolves
        var open = pending.ToList();
        bool progress;
        do
        {
            progress = false;
            foreach (var item in open.ToList())
            {
                if (item.Targets.Count != 1 || !links.TryGetValue(item.Targets[0], out var source))
                {
                    continue;
                }

                foreach (var parent in item.Parents)
                {
                    if (parent == item.Targets[0] || links.ContainsKey(parent))
                    {
                        continue;
                    }

                    links[parent] = source.Select(l => l with { ParentKey = parent, Hedged = l.Hedged || item.Hedged, Origin = OriginDictionary }).ToList();
                }

                open.Remove(item);
                progress = true;
            }
        }
        while (progress);

        foreach (var item in open)
        {
            report.Skip(item.Key, OriginDictionary, ReasonOpen, $"same as {string.Join(",", item.Targets)} has no components");
        }
    }

    private static List<CompositionLinkResult> BuildLinks(string parent, ParsedDerivation parsed, IReadOnlyList<(string? Key, string? Form)> components, string origin)
    {
        var kinds = new string[components.Count];
        switch (parsed.Type)
        {
            case "borrowed":
                kinds[0] = StrongsComposition.KindBorrowedFrom;

                break;
            case "variant":
                kinds[0] = StrongsComposition.KindVariantOf;

                break;
            case "derived" when components.Count == 1:
                kinds[0] = StrongsComposition.KindDerivedFrom;

                break;
            default:
                AssignCompoundKinds(components, kinds);

                break;
        }

        return components.Select((c, i) => new CompositionLinkResult(parent, c.Key, c.Form, kinds[i], (short)(i + 1), parsed.Hedged, origin)).ToList();
    }

    /// <summary>Leading prepositions/prefix forms are <c>prefix</c> (never all parts); the last part is the <c>stem</c> when exactly one part follows them, else every remaining part is a <c>compoundPart</c>.</summary>
    private static void AssignCompoundKinds(IReadOnlyList<(string? Key, string? Form)> components, string[] kinds)
    {
        var prefixes = 0;
        while (prefixes < components.Count - 1 && IsPrefix(components[prefixes]))
        {
            kinds[prefixes] = StrongsComposition.KindPrefix;
            prefixes++;
        }

        var rest = components.Count - prefixes;
        for (var i = prefixes; i < components.Count; i++)
        {
            kinds[i] = rest == 1 ? StrongsComposition.KindStem : StrongsComposition.KindCompoundPart;
        }
    }

    private static bool IsPrefix((string? Key, string? Form) component) =>
        component.Key is null ? component.Form is not null : VocabRootPrefill.IsPrepositionKey(component.Key) || ExtraPrefixes.Values.Any(p => p.Key == component.Key);

    // ---- phrase parsing ----

    private static ParsedDerivation Parse(string derivation)
    {
        var text = derivation.Trim();
        var semicolon = text.IndexOf(';');
        var head = (semicolon >= 0 ? text[..semicolon] : text).Trim();
        var hedged = false;

        head = AramaicPattern().Replace(head, string.Empty);
        var hedge = HedgePattern().Match(head);
        if (hedge.Success)
        {
            hedged = true;
            head = head[hedge.Length..];
        }

        if (head.Length == 0)
        {
            return new ParsedDerivation("none", "none", hedged, []);
        }

        var origin = OriginPattern().Match(head);
        if (origin.Success)
        {
            var bare = BareRefPattern().Match(origin.Groups["rest"].Value);
            var language = origin.Groups["lang"].Value.ToLowerInvariant();
            if (bare.Success && language is not "foreign")
            {
                return new ParsedDerivation("borrowed", "borrowed", hedged, [new Ref(bare.Groups[1].Value[0], int.Parse(bare.Groups[2].Value), null)]);
            }

            return new ParsedDerivation("foreign", "foreign", hedged, []);
        }

        if (head.StartsWith("of uncertain", StringComparison.OrdinalIgnoreCase))
        {
            return new ParsedDerivation("uncertain", "uncertain", hedged, []);
        }

        var matches = RefPattern().Matches(head);
        if (matches.Count == 0)
        {
            if (PrimitivePattern().IsMatch(head))
            {
                return new ParsedDerivation("primitive", "primitive", hedged, []);
            }

            if (head.Contains("unused root", StringComparison.OrdinalIgnoreCase))
            {
                return new ParsedDerivation("unused root", "none", hedged, []);
            }

            return new ParsedDerivation("other (no number)", "none", hedged, []);
        }

        if (PrimitivePattern().IsMatch(head))
        {
            return new ParsedDerivation("primitive with number", "unparsed", hedged, []);
        }

        // walk the numbers: the word in parentheses after a number belongs to it, further parentheses are comments
        var refs = new List<Ref>();
        var between = new List<string>();
        var position = 0;
        var pre = string.Empty;
        string trailing;
        foreach (Match match in matches)
        {
            if (match.Index < position)
            {
                continue; // a number inside a comment
            }

            var gap = head[position..match.Index];
            if (refs.Count == 0)
            {
                pre = gap;
            }
            else
            {
                between.Add(gap);
            }

            var end = match.Index + match.Length;
            string? word = null;
            var wordMatch = CommentPattern().Match(head, end);
            if (wordMatch.Success)
            {
                word = wordMatch.Value.Trim().Trim('(', ')').Trim();
                end += wordMatch.Length;
                var comment = CommentPattern().Match(head, end);
                while (comment.Success)
                {
                    end += comment.Length;
                    comment = CommentPattern().Match(head, end);
                }
            }

            refs.Add(new Ref(match.Groups[1].Value[0], int.Parse(match.Groups[2].Value), string.IsNullOrWhiteSpace(word) || BareRefPattern().IsMatch($"({word})") ? null : word));
            position = end;
        }

        trailing = head[position..];
        var normalizedPre = string.Join(' ', pre.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        var phrase = (normalizedPre.Length == 0 ? "(number)" : normalizedPre) + (refs.Count > 1 ? " [compound]" : string.Empty);

        if (RelatedPattern().IsMatch(normalizedPre))
        {
            return new ParsedDerivation(phrase, "unparsed", hedged, refs);
        }

        if (LeadingAndPattern().IsMatch(trailing) || trailing.Contains('(') || between.Any(b => !OnlyWords(b, ConnectorWords)))
        {
            return new ParsedDerivation(phrase, "partial", hedged, refs);
        }

        var preWords = normalizedPre.Replace(",", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (preWords.Any(w => !RelationWords.Contains(w)))
        {
            return new ParsedDerivation(phrase, "unparsed", hedged, refs);
        }

        var firstLetter = refs[0].Letter;
        if (refs.Any(r => r.Letter != firstLetter))
        {
            return new ParsedDerivation(phrase, "unparsed", hedged, refs);
        }

        if (normalizedPre == "from the same as")
        {
            return new ParsedDerivation("from the same as", refs.Count == 1 ? "sameAs" : "unparsed", hedged, refs);
        }

        if (VariantPhrases.Contains(normalizedPre))
        {
            return new ParsedDerivation(phrase, refs.Count == 1 ? "variant" : "unparsed", hedged, refs);
        }

        if (normalizedPre.Contains("same as", StringComparison.Ordinal))
        {
            return new ParsedDerivation(phrase, "unparsed", hedged, refs);
        }

        return new ParsedDerivation(phrase, "derived", hedged, refs);
    }

    private static bool OnlyWords(string text, HashSet<string> allowed) =>
        text.ToLowerInvariant().Replace(",", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).All(allowed.Contains);

    // ---- number -> STEP key ----

    /// <summary>
    /// The five-step rule: one row; else the rows whose spelling equals the lemma/word; else the one row without Extra; parent side only: all rows of the same
    /// spelling; otherwise ambiguous. No row at all is <c>unmapped</c>.
    /// </summary>
    private static MapResult MapNumber(Index index, char letter, int number, string? word, bool parentSide)
    {
        var candidates = index.ByNumber[(letter, number)].ToList();
        var name = $"{letter}{number}";
        if (candidates.Count == 0)
        {
            return new MapResult([], ReasonUnmapped, name);
        }

        if (candidates.Count == 1)
        {
            return new MapResult([candidates[0].Key], null, name);
        }

        if (!string.IsNullOrWhiteSpace(word))
        {
            var normalizedWord = VocabText.Normalize(word);
            var spelled = candidates.Where(r => Spellings(r).Contains(normalizedWord)).ToList();
            if (spelled.Count == 1)
            {
                return new MapResult([spelled[0].Key], null, name);
            }

            if (spelled.Count > 1)
            {
                candidates = spelled;
            }
        }

        var plain = candidates.Where(r => string.IsNullOrEmpty(r.Extra)).ToList();
        if (plain.Count == 1)
        {
            return new MapResult([plain[0].Key], null, name);
        }

        if (parentSide && candidates.Select(r => VocabText.Normalize(r.OriginalWordNoDiacritics)).Distinct().Count() == 1)
        {
            return new MapResult(candidates.Select(r => r.Key).ToList(), null, name);
        }

        return new MapResult([], ReasonAmbiguous, $"{name}: {string.Join(",", candidates.Select(r => r.Key))}");
    }

    // ---- source 2: Abbott-Smith ----

    private sealed record Failure(string Origin, string Reason, string Detail);

    private static List<CompositionLinkResult>? AbbottSmith(CompositionLexiconRow row, Index index, out Failure? failure)
    {
        failure = null;
        var paren = ParenthesisDerivation(row, index, out var parenFailure);
        if (paren is not null)
        {
            return paren;
        }

        var hyphen = HyphenHead(row, index, out var hyphenFailure);
        if (hyphen is not null)
        {
            return hyphen;
        }

        failure = hyphenFailure ?? parenFailure;

        return null;
    }

    private static List<CompositionLinkResult>? ParenthesisDerivation(CompositionLexiconRow row, Index index, out Failure? failure)
    {
        failure = null;
        var segments = LineBreakPattern().Split(row.Lexicon!);
        if (segments.Length < 3)
        {
            return null;
        }

        var match = ParenthesisSegmentPattern().Match(segments[1]);
        if (!match.Success)
        {
            return null;
        }

        var components = new List<(string? Key, string? Form)>();
        foreach (var rawPiece in match.Groups["inner"].Value.Split(','))
        {
            var piece = rawPiece.Trim().TrimStart('+').Trim();
            var token = piece.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim(';', '.', ':') ?? string.Empty;
            if (!IsGreekToken(token))
            {
                break; // gloss, "whence", "altern. for": the derivation is what came before
            }

            if (token.EndsWith('-') && ExtraPrefixes.TryGetValue(VocabText.Normalize(token.TrimEnd('-')), out var prefix))
            {
                components.Add(prefix);

                continue;
            }

            var lemma = VocabRootPrefill.ResolveRoot(token, index.GreekLemmas.ToLookup(l => l.Normalized, StringComparer.Ordinal), out var reason);
            if (lemma is null)
            {
                failure = new Failure(OriginAbbottParen, reason.StartsWith("root ambiguous", StringComparison.Ordinal) ? ReasonAmbiguous : ReasonUnmapped, $"{row.Key} ({match.Groups["inner"].Value.Trim()}): {reason}");

                return null;
            }

            components.Add((lemma.Key, null));
        }

        if (components.Count == 0 || components.All(IsPrefix) || components.Any(c => c.Key == row.Key))
        {
            return null;
        }

        var kind = new ParsedDerivation("abbott", components.Count == 1 ? "derived" : "compound", false, []);

        return BuildLinks(row.Key, kind, components, OriginAbbottParen);
    }

    private static List<CompositionLinkResult>? HyphenHead(CompositionLexiconRow row, Index index, out Failure? failure)
    {
        failure = null;
        var headword = VocabRootPrefill.Headword(row.Lexicon);
        if (headword is null || !headword.Contains('-') || headword.StartsWith('-') || headword.EndsWith('-') || !IsGreekToken(headword))
        {
            return null;
        }

        var parts = headword.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Any(p => p.Length == 0))
        {
            return null;
        }

        var lookup = index.GreekLemmas.ToLookup(l => l.Normalized, StringComparer.Ordinal);
        var components = new List<(string? Key, string? Form)>();
        foreach (var part in parts[..^1])
        {
            var normalized = VocabText.Normalize(part);
            if (normalized == "αν")
            {
                failure = new Failure(OriginAbbottHyphen, ReasonAmbiguous, $"{row.Key} {headword}: ἀν- is privative or ἀνά");

                return null;
            }

            if (VocabRootPrefill.TryPrepositionKey(normalized, out var preposition))
            {
                components.Add((preposition, null));
            }
            else if (ExtraPrefixes.TryGetValue(normalized, out var extra))
            {
                components.Add(extra);
            }
            else
            {
                var whole = VocabRootPrefill.ResolveRoot(part, lookup, out var wholeReason);
                if (whole is null)
                {
                    failure = new Failure(OriginAbbottHyphen, ReasonUnmapped, $"{row.Key} {headword}: no prefix: {part} ({wholeReason})");

                    return null;
                }

                components.Add((whole.Key, null));
            }
        }

        var root = VocabRootPrefill.ResolveRoot(parts[^1], lookup, out var reason);
        if (root is null)
        {
            failure = new Failure(OriginAbbottHyphen, reason.StartsWith("root ambiguous", StringComparison.Ordinal) ? ReasonAmbiguous : ReasonUnmapped, $"{row.Key} {headword}: {reason}");

            return null;
        }

        if (root.Key == row.Key || components.Any(c => c.Key == row.Key))
        {
            return null;
        }

        components.Add((root.Key, null));

        return BuildLinks(row.Key, new ParsedDerivation("abbott", "compound", false, []), components, OriginAbbottHyphen);
    }

    private static bool IsGreekToken(string token)
    {
        var letters = token.Where(c => c != '-' && c != '\'' && c != '’').ToList();
        if (letters.Count == 0)
        {
            return false;
        }

        return letters.All(c => c is >= 'Ͱ' and <= 'Ͽ' || c is >= 'ἀ' and <= '῿' || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark);
    }
}
