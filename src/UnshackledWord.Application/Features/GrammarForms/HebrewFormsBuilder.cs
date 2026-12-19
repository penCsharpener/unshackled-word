using System.Text.RegularExpressions;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Turns the distinct Hebrew/Aramaic spellings into <c>LemmaFormGroups</c> and <c>LemmaForms</c> rows (roadmap 0037.5). Pure, like
/// <see cref="GreekFormsBuilder"/>. A word contributes its <b>root segment</b> only: <c>Hc/Vqw3ms</c> + <c>וַ/יָּ֣קָם</c> becomes code <c>Vqw3ms</c> and
/// form <c>יָּקָם</c> (prefixes such as וַ, הַ, בְּ are dropped, cantillation is stripped, vowels stay). A pronominal suffix segment (<c>Sp3ms</c>) stays part of
/// the form and becomes the key <c>Suffix = 3ms</c>.
/// <para>
/// Precision over coverage: a word is skipped (and counted per reason in <see cref="GrammarFormsBuild.SkipReasons"/>) when its segment counts differ between
/// grammar, Strong's and text, when STEP's root (the braces in the Strong's string) is not the decoder's root segment, when it has a suffix that is not a
/// plain pronominal one, when the code lacks a key its table needs, or when no lexicon lemma exists. Nothing is guessed.
/// </para>
/// </summary>
public static partial class HebrewFormsBuilder
{
    public const int MaxGloss = 200;
    public const int MaxTransliteration = 100;
    public const int MaxLemma = 100;

    public const string ReasonSegmentMismatch = "segmentMismatch";
    public const string ReasonRootMismatch = "rootMismatch";
    public const string ReasonSuffix = "suffix";
    public const string ReasonCode = "code";
    public const string ReasonLexicon = "lexicon";
    public const string ReasonForm = "form";
    public const string ReasonAmbiguousSuffix = "ambiguousSuffix";
    public const string ReasonMixedLanguage = "mixedLanguage";

    [GeneratedRegex(@"^Sp([123][mfcb][sp])$")]
    private static partial Regex PronominalSuffix();

    [GeneratedRegex(@"\{([^{}]+)\}")]
    private static partial Regex Braces();

    private sealed record Word(LemmaGroupKey Group, string Language, string Strongs, string Code, string? Suffix, MorphologyKeys Keys, string ParadigmGroup,
        string Form, string FormKey, int Occurrences, HebrewLexiconEntry Entry);

    public static GrammarFormsBuild Build(IEnumerable<HebrewWordFormSource> sources, IReadOnlyDictionary<string, HebrewLexiconEntry> lexicon)
    {
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var skippedCodes = new SortedSet<string>(StringComparer.Ordinal);
        var words = new List<Word>();

        void Skip(string reason, int count)
        {
            reasons[reason] = reasons.GetValueOrDefault(reason) + count;
        }

        foreach (var source in sources)
        {
            var word = Convert(source, lexicon, out var reason, out var skippedCode);
            if (word is null)
            {
                Skip(reason!, source.Occurrences);
                if (skippedCode is not null)
                {
                    skippedCodes.Add(skippedCode);
                }

                continue;
            }

            words.Add(word);
        }

        // One group has one language; the minority spelling of a (never observed) mixed group is skipped, not guessed.
        var languageOf = words
            .GroupBy(w => w.Group)
            .ToDictionary(g => g.Key, g => g.GroupBy(w => w.Language).OrderByDescending(l => l.Sum(w => w.Occurrences)).ThenBy(l => l.Key, StringComparer.Ordinal).First().Key);
        var kept = new List<Word>(words.Count);
        foreach (var word in words)
        {
            if (word.Language == languageOf[word.Group])
            {
                kept.Add(word);
            }
            else
            {
                Skip(ReasonMixedLanguage, word.Occurrences);
            }
        }

        var lemmaKeys = LemmaGroupKey.AssignLemmaKeys(kept.Select(w => KeyValuePair.Create(w.Group, w.Occurrences)));

        // LemmaForms is unique per (Strongs, Code, FormKey) without the suffix: the same text with two different suffixes cannot be told apart, so it is not written.
        var forms = new List<LemmaFormRow>();
        foreach (var byIdentity in kept.GroupBy(w => (w.Group, w.Strongs, w.Code, w.FormKey)))
        {
            var suffixes = byIdentity.Select(w => w.Suffix).Distinct().ToList();
            if (suffixes.Count > 1)
            {
                Skip(ReasonAmbiguousSuffix, byIdentity.Sum(w => w.Occurrences));
                continue;
            }

            var spellings = byIdentity
                .GroupBy(w => w.Form, StringComparer.Ordinal)
                .Select(s => (Form: s.Key, Count: s.Sum(w => w.Occurrences)))
                .OrderByDescending(s => s.Count)
                .ThenBy(s => s.Form, StringComparer.Ordinal)
                .Select(s => s.Form)
                .ToList();
            var first = byIdentity.First();

            forms.Add(new LemmaFormRow(lemmaKeys[byIdentity.Key.Group], byIdentity.Key.Strongs, LemmaFormCorpus.Ot, LemmaFormStatus.Confirmed, byIdentity.Key.Code,
                first.ParadigmGroup, first.Keys, first.Suffix, spellings[0], byIdentity.Key.FormKey, spellings[1..], byIdentity.Sum(w => w.Occurrences)));
        }

        forms = [.. forms
            .OrderBy(f => f.LemmaKey, StringComparer.Ordinal)
            .ThenBy(f => f.Strongs, StringComparer.Ordinal)
            .ThenBy(f => f.Code, StringComparer.Ordinal)
            .ThenBy(f => f.FormKey, StringComparer.Ordinal)];

        // Groups count only the words that became rows.
        var written = forms.Select(f => (f.LemmaKey, f.Strongs, f.Code, f.FormKey)).ToHashSet();
        var groups = kept
            .Where(w => written.Contains((lemmaKeys[w.Group], w.Strongs, w.Code, w.FormKey)))
            .GroupBy(w => w.Group)
            .Select(g =>
            {
                var variants = g
                    .GroupBy(w => w.Strongs, StringComparer.Ordinal)
                    .Select(v => (Strongs: v.Key, Count: v.Sum(w => w.Occurrences), Entry: v.First().Entry))
                    .OrderByDescending(v => v.Count)
                    .ThenBy(v => v.Strongs, StringComparer.Ordinal)
                    .ToList();
                var lead = variants[0].Entry;

                return new LemmaFormGroupRow(languageOf[g.Key], lemmaKeys[g.Key], g.Key.BaseStrongs, g.Key.Lemma, Cut(lead.LemmaNoDiacritics, MaxLemma),
                    Cut(lead.Transliteration, MaxTransliteration), Cut(lead.Gloss, MaxGloss), g.Key.PartOfSpeech,
                    variants.Select(v => v.Strongs).Order(StringComparer.Ordinal).ToList(), CountNt: 0, CountOt: g.Sum(w => w.Occurrences));
            })
            .OrderBy(g => g.LemmaKey, StringComparer.Ordinal)
            .ToList();

        return new GrammarFormsBuild(groups, forms, reasons.Values.Sum(), skippedCodes.ToList(), reasons);
    }

    /// <summary>The Hebrew paradigm group: the shared one, but pronouns and a standalone article have no case/gender table and are listed as single forms.</summary>
    public static string? ParadigmGroupOf(MorphologyKeys keys)
    {
        if (keys.PartOfSpeech is MorphologyKey.Pronoun or MorphologyKey.Article)
        {
            return ParadigmGroup.Indeclinable;
        }

        var group = ParadigmGroup.Of(keys);
        return group switch
        {
            ParadigmGroup.Finite or ParadigmGroup.Imperative when keys.Person is null || keys.Number is null || keys.Gender is null => null,
            ParadigmGroup.Participle when keys.Number is null || keys.Gender is null => null,
            ParadigmGroup.Nominal when keys.State is null => null,
            _ => group,
        };
    }

    /// <summary>The root segment of one word: code, pronominal suffix and the key of the form (root + suffix text, no prefixes, no cantillation).</summary>
    public sealed record RootForm(HebrewMorphologyResult Decoded, string Code, string? Suffix, string FormKey, string Language);

    /// <summary>Null (with <paramref name="reason"/>) when the word cannot be reduced to its root segment without guessing.</summary>
    public static RootForm? SplitRoot(string grammar, string hebrewNormalised, out string? reason)
    {
        reason = null;
        var decoded = HebrewMorphologyDecoder.Decode(grammar);
        if (decoded.RootIndex < 0 || decoded.Root.IsEmpty)
        {
            reason = ReasonCode;
            return null;
        }

        var texts = hebrewNormalised.Split('/');
        if (texts.Length != decoded.SegmentCodes.Count)
        {
            reason = ReasonSegmentMismatch;
            return null;
        }

        string? suffix = null;
        var tail = decoded.SegmentCodes.Count - 1 - decoded.RootIndex;
        if (tail > 1)
        {
            reason = ReasonSuffix;
            return null;
        }

        if (tail == 1)
        {
            var match = PronominalSuffix().Match(decoded.SegmentCodes[^1]);
            if (!match.Success)
            {
                reason = ReasonSuffix;
                return null;
            }

            suffix = match.Groups[1].Value;
        }

        // STEP appends the verse-end sign and the paragraph marker after a backslash ("וֹ\׃\ \ס"): that is not part of the word.
        var formKey = FormKeyNormalizer.Key(string.Concat(texts[decoded.RootIndex..].Select(t => t.Split('\\')[0])), LemmaLanguage.Hebrew);
        if (formKey.Length == 0)
        {
            reason = ReasonForm;
            return null;
        }

        return new RootForm(decoded, decoded.SegmentCodes[decoded.RootIndex], suffix, formKey, decoded.IsAramaic ? LemmaLanguage.Aramaic : LemmaLanguage.Hebrew);
    }

    private static Word? Convert(HebrewWordFormSource source, IReadOnlyDictionary<string, HebrewLexiconEntry> lexicon, out string? reason, out string? skippedCode)
    {
        skippedCode = null;
        var root = SplitRoot(source.Grammar, source.HebrewNormalised, out reason);
        if (root is null)
        {
            return null;
        }

        var decoded = root.Decoded;
        var strongs = source.DisambiguatedStrongs.Split('/');
        if (strongs.Length != decoded.SegmentCodes.Count)
        {
            reason = ReasonSegmentMismatch;
            return null;
        }

        // STEP marks the root of the word with braces; it must be the segment the decoder calls root (in "ל/וֹ" STEP's root is the suffix pronoun, the decoder's the preposition).
        var braceSegments = Enumerable.Range(0, strongs.Length).Where(i => strongs[i].Contains('{')).ToList();
        if (braceSegments.Count != 1 || braceSegments[0] != decoded.RootIndex)
        {
            reason = ReasonRootMismatch;
            return null;
        }

        var strongsMatch = Braces().Match(strongs[decoded.RootIndex]);
        var rootStrongs = strongsMatch.Success ? strongsMatch.Groups[1].Value.Trim() : null;
        if (LemmaGroupKey.BaseOf(rootStrongs) is null)
        {
            reason = ReasonLexicon;
            return null;
        }

        var paradigmGroup = ParadigmGroupOf(decoded.Root);
        if (paradigmGroup is null)
        {
            reason = ReasonCode;
            skippedCode = root.Code;
            return null;
        }

        if (!lexicon.TryGetValue(rootStrongs!, out var entry))
        {
            reason = ReasonLexicon;
            return null;
        }

        var group = LemmaGroupKey.Create(rootStrongs, entry.Lemma, LemmaGroupKey.GroupPartOfSpeech(root.Code, decoded.Root));
        if (group is null || group.Value.Lemma.Length > MaxLemma)
        {
            reason = ReasonLexicon;
            return null;
        }

        // The key is also the displayed form: cantillation is not part of it (roadmap 0037.5: "Wayyiqtol 3ms = יָּקָם"), vowels and dagesh are.
        return new Word(group.Value, root.Language, rootStrongs!, root.Code, root.Suffix, decoded.Root, paradigmGroup, root.FormKey, root.FormKey, source.Occurrences, entry);
    }

    private static string Cut(string value, int max)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max].TrimEnd();
    }
}
