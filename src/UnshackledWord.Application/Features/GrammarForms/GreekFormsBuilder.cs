using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms;

/// <summary>
/// Turns the distinct Greek NT spellings into <c>LemmaFormGroups</c> and <c>LemmaForms</c> rows (roadmap 0037.1). Pure: decoding comes in as a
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
                if (paradigmGroup is null)
                {
                    skippedCodes.Add(source.Code);
                }

                continue;
            }

            words.Add((group.Value, source, keys, paradigmGroup, form, formKey));
        }

        var lemmaKeys = LemmaGroupKey.AssignLemmaKeys(words.Select(w => KeyValuePair.Create(w.Group, w.Source.Occurrences)));

        var forms = words
            .GroupBy(w => (w.Group, w.Source.Strongs, w.Source.Code, w.FormKey))
            .Select(g =>
            {
                var spellings = g
                    .GroupBy(w => w.Form, StringComparer.Ordinal)
                    .Select(s => (Form: s.Key, Count: s.Sum(w => w.Source.Occurrences)))
                    .OrderByDescending(s => s.Count)
                    .ThenBy(s => s.Form, StringComparer.Ordinal)
                    .Select(s => s.Form)
                    .ToList();
                var first = g.First();

                return new LemmaFormRow(lemmaKeys[g.Key.Group], g.Key.Strongs, LemmaFormCorpus.Nt, LemmaFormStatus.Confirmed, g.Key.Code, first.ParadigmGroup,
                    first.Keys, Suffix: null, spellings[0], g.Key.FormKey, spellings[1..], g.Sum(w => w.Source.Occurrences));
            })
            .OrderBy(f => f.LemmaKey, StringComparer.Ordinal)
            .ThenBy(f => f.Strongs, StringComparer.Ordinal)
            .ThenBy(f => f.Code, StringComparer.Ordinal)
            .ThenBy(f => f.FormKey, StringComparer.Ordinal)
            .ToList();

        var groups = words
            .GroupBy(w => w.Group)
            .Select(g =>
            {
                var variants = g
                    .GroupBy(w => w.Source.Strongs, StringComparer.Ordinal)
                    .Select(v => (Strongs: v.Key, Count: v.Sum(w => w.Source.Occurrences)))
                    .OrderByDescending(v => v.Count)
                    .ThenBy(v => v.Strongs, StringComparer.Ordinal)
                    .ToList();
                var noDiacritics = MostFrequent(g.Select(w => (w.Source.LemmaNoDiacritics, w.Source.Occurrences)));
                var entry = variants.Select(v => lexicon.GetValueOrDefault(v.Strongs)).FirstOrDefault(e => e is not null);

                return new LemmaFormGroupRow(LemmaLanguage.Greek, lemmaKeys[g.Key], g.Key.BaseStrongs, g.Key.Lemma, Cut(noDiacritics, MaxLemma),
                    Cut(entry?.Transliteration ?? string.Empty, MaxTransliteration), Cut(entry?.Gloss ?? string.Empty, MaxGloss), g.Key.PartOfSpeech,
                    variants.Select(v => v.Strongs).Order(StringComparer.Ordinal).ToList(), CountNt: g.Sum(w => w.Source.Occurrences));
            })
            .OrderBy(g => g.LemmaKey, StringComparer.Ordinal)
            .ToList();

        return new GrammarFormsBuild(groups, forms, skippedWords, skippedCodes.ToList());
    }

    private static string MostFrequent(IEnumerable<(string Value, int Count)> values) => values
        .GroupBy(v => v.Value.Trim(), StringComparer.Ordinal)
        .Select(v => (Value: v.Key, Count: v.Sum(x => x.Count)))
        .OrderByDescending(v => v.Count)
        .ThenBy(v => v.Value, StringComparer.Ordinal)
        .Select(v => v.Value)
        .First();

    private static string Cut(string value, int max)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max].TrimEnd();
    }
}
