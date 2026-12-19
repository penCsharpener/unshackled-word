using System.Globalization;
using System.Text;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Turns the distinct Greek NT and LXX spellings into <c>LemmaFormGroups</c> and <c>LemmaForms</c> rows (roadmap 0037.1, LXX 0037.6). An LXX word whose
/// base number, lemma and part of speech equal an NT group lands in that group (<c>Corpus = lxx</c>, status of its tag); otherwise it makes an
/// LXX-only group. NT words alone decide the <c>LemmaKey</c>s, so adding LXX words never renames an NT group. Pure: decoding comes in as a
/// lookup (the rebuild passes <c>MorphologyCodeIndex</c>). A word is skipped, not guessed, when its Strong's number, lemma, code
/// (<see cref="ParadigmGroup.Of"/>) or form (nothing left after <see cref="FormKeyNormalizer"/>) cannot be used.
/// </summary>
public static class GreekFormsBuilder
{
    public const int MaxGloss = 200;
    public const int MaxTransliteration = 100;
    public const int MaxLemma = 100;

    public static GrammarFormsBuild Build(IEnumerable<GreekWordFormSource> sources, Func<string, MorphologyKeys> decode,
        IReadOnlyDictionary<string, LemmaLexiconEntry> lexicon)
    {
        var skippedWords = 0;
        var skippedCodes = new SortedSet<string>(StringComparer.Ordinal);
        var words = new List<(LemmaGroupKey Group, GreekWordFormSource Source, MorphologyKeys Keys, string ParadigmGroup, string Form, string FormKey)>();
        var skippedByCorpus = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var source in sources)
        {
            var keys = decode(source.Code);
            var paradigmGroup = ParadigmGroup.Of(keys);
            var group = LemmaGroupKey.Create(source.Strongs, source.Lemma, LemmaGroupKey.GroupPartOfSpeech(source.Code, keys));
            var form = FormKeyNormalizer.Display(source.Greek);
            var formKey = FormKeyNormalizer.Key(source.Greek, LemmaLanguage.Greek);

            if (paradigmGroup is null || group is null || formKey.Length == 0 || group.Value.Lemma.Length > MaxLemma)
            {
                skippedWords += source.Occurrences;
                skippedByCorpus[source.Corpus] = skippedByCorpus.GetValueOrDefault(source.Corpus) + source.Occurrences;
                if (paradigmGroup is null)
                {
                    skippedCodes.Add(source.Code);
                }

                continue;
            }

            words.Add((group.Value, source, keys, paradigmGroup, form, formKey));
        }

        var lemmaKeys = AssignKeys(words.Select(w => (w.Group, w.Source.Corpus, w.Source.Occurrences)));

        var forms = words
            .GroupBy(w => (w.Group, w.Source.Strongs, w.Source.Corpus, w.Source.Status, w.Source.Code, w.FormKey))
            .Select(g =>
            {
                var spellings = g
                    .GroupBy(w => w.Form, StringComparer.Ordinal)
                    .Select(s => (Form: s.Key, Count: s.Sum(w => w.Source.Occurrences)))
                    .OrderBy(s => FormKeyNormalizer.AccentCount(s.Form) > 1)
                    .ThenByDescending(s => s.Count)
                    .ThenBy(s => s.Form, StringComparer.Ordinal)
                    .Select(s => s.Form)
                    .ToList();
                var first = g.First();

                return new LemmaFormRow(lemmaKeys[g.Key.Group], g.Key.Strongs, g.Key.Corpus, g.Key.Status, g.Key.Code, first.ParadigmGroup,
                    first.Keys, Suffix: null, spellings[0], g.Key.FormKey, spellings[1..], g.Sum(w => w.Source.Occurrences));
            })
            .OrderBy(f => f.LemmaKey, StringComparer.Ordinal)
            .ThenBy(f => f.Strongs, StringComparer.Ordinal)
            .ThenBy(f => f.Code, StringComparer.Ordinal)
            .ThenBy(f => f.FormKey, StringComparer.Ordinal)
            .ThenBy(f => f.Corpus, StringComparer.Ordinal)
            .ThenBy(f => f.Status, StringComparer.Ordinal)
            .ToList();

        var groups = words
            .GroupBy(w => w.Group)
            .Select(g =>
            {
                // Variants and the lemma without diacritics come from the NT words when the group has any (so they do not change with the LXX), else from the LXX words.
                var hasNt = g.Any(w => w.Source.Corpus == LemmaFormCorpus.Nt);
                var basis = hasNt ? g.Where(w => w.Source.Corpus == LemmaFormCorpus.Nt).ToList() : g.ToList();
                var variants = g
                    .GroupBy(w => w.Source.Strongs, StringComparer.Ordinal)
                    .Select(v => (Strongs: v.Key, Count: v.Where(w => !hasNt || w.Source.Corpus == LemmaFormCorpus.Nt).Sum(w => w.Source.Occurrences)))
                    .OrderByDescending(v => v.Count)
                    .ThenBy(v => v.Strongs, StringComparer.Ordinal)
                    .ToList();
                var noDiacritics = MostFrequent(basis.Select(w => (w.Source.LemmaNoDiacritics, w.Source.Occurrences)));
                var entry = variants.Select(v => lexicon.GetValueOrDefault(v.Strongs)).FirstOrDefault(e => e is not null);

                return new LemmaFormGroupRow(LemmaLanguage.Greek, lemmaKeys[g.Key], g.Key.BaseStrongs, g.Key.Lemma, Cut(noDiacritics, MaxLemma),
                    Cut(entry?.Transliteration ?? string.Empty, MaxTransliteration), Cut(entry?.Gloss ?? string.Empty, MaxGloss), g.Key.PartOfSpeech,
                    variants.Select(v => v.Strongs).Order(StringComparer.Ordinal).ToList(),
                    CountNt: g.Where(w => w.Source.Corpus == LemmaFormCorpus.Nt).Sum(w => w.Source.Occurrences),
                    CountLxxConfirmed: g.Where(w => w.Source.Corpus == LemmaFormCorpus.Lxx && w.Source.Status == LemmaFormStatus.Confirmed).Sum(w => w.Source.Occurrences),
                    CountLxxProposed: g.Where(w => w.Source.Corpus == LemmaFormCorpus.Lxx && w.Source.Status == LemmaFormStatus.Proposed).Sum(w => w.Source.Occurrences));
            })
            .OrderBy(g => g.LemmaKey, StringComparer.Ordinal)
            .ToList();

        var skipReasons = skippedByCorpus.Count > 1 || skippedByCorpus.ContainsKey(LemmaFormCorpus.Lxx)
            ? skippedByCorpus.ToDictionary(k => $"{k.Key}-unusable", k => k.Value)
            : null;

        return new GrammarFormsBuild(groups, forms, skippedWords, skippedCodes.ToList(), skipReasons);
    }

    /// <summary>
    /// The <c>LemmaKey</c> of every group. NT words alone rank the parts of speech of one base number and lemma (as before 0037.6); a group without NT words
    /// (LXX only) is ranked by its LXX words after them and is qualified with its part of speech whenever an NT group has the same base number and lemma.
    /// </summary>
    internal static IReadOnlyDictionary<LemmaGroupKey, string> AssignKeys(IEnumerable<(LemmaGroupKey Group, string Corpus, int Occurrences)> words)
    {
        var list = words.ToList();
        var result = new Dictionary<LemmaGroupKey, string>(LemmaGroupKey.AssignLemmaKeys(
            list.Where(w => w.Corpus == LemmaFormCorpus.Nt).Select(w => KeyValuePair.Create(w.Group, w.Occurrences))));

        var lxxOnly = list.Where(w => !result.ContainsKey(w.Group)).ToList();
        var ntLemmas = result.Keys.Select(k => (k.BaseStrongs, k.Lemma)).ToHashSet();
        foreach (var sameLemma in lxxOnly.GroupBy(w => (w.Group.BaseStrongs, w.Group.Lemma)))
        {
            var ranked = sameLemma
                .GroupBy(w => w.Group)
                .Select(g => (Key: g.Key, Count: g.Sum(w => w.Occurrences)))
                .OrderByDescending(g => g.Count)
                .ThenBy(g => g.Key.PartOfSpeech, StringComparer.Ordinal)
                .ToList();
            var taken = ntLemmas.Contains(sameLemma.Key);
            for (var i = 0; i < ranked.Count; i++)
            {
                result[ranked[i].Key] = ranked[i].Key.Format(qualified: taken || i > 0);
            }
        }

        return result;
    }

    private static string MostFrequent(IEnumerable<(string Value, int Count)> values) => values
        .GroupBy(v => v.Value.Trim(), StringComparer.Ordinal)
        .Select(v => (Value: v.Key, Count: v.Sum(x => x.Count)))
        .OrderByDescending(v => v.Count)
        .ThenBy(v => v.Value, StringComparer.Ordinal)
        .Select(v => v.Value)
        .First();

    /// <summary>Lowercase without accents, breathings and iota subscript (<c>λύω</c> → <c>λυω</c>), as STEP's <c>LemmaNoDiacritics</c>.</summary>
    public static string StripDiacritics(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                plain.Append(c);
            }
        }

        return plain.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private static string Cut(string value, int max)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max].TrimEnd();
    }
}
