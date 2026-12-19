using UnshackledWord.Application.Features.GrammarSearch;
using UnshackledWord.Application.Features.Lxx;

namespace UnshackledWord.Application.Features.GrammarForms.Glosses;

/// <summary>
/// The decoded German label of a form for the <c>form-gloss</c> package (roadmap 0037.7, pure): Greek codes through <see cref="GreekMorphologyCode"/>
/// ("Verb Aorist Aktiv Indikativ 3. Person Singular"), Hebrew and Aramaic rows from their decoded columns with the labels of the grammar search vocabulary
/// ("Verb Qal Perfekt (Qatal) 3. Person Singular maskulin, Suffix 3ms").
/// </summary>
public static class FormGlossLabel
{
    private static readonly Dictionary<string, Dictionary<string, string>> ByKey = GrammarVocabulary.Keys
        .Where(k => k.Kind == GrammarKeyKind.Morphology && !k.GermanOnly)
        .ToDictionary(k => k.Name, k => k.Values.GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.First().De));

    public static string For(FormGlossCandidateRow row)
    {
        if (row.Language == "grc" && GreekMorphologyCode.Parse(row.Code) is { } parse)
        {
            return parse.German;
        }

        var words = new List<string>();
        Add(words, "Wortart", row.PartOfSpeech);
        Add(words, "Stamm", row.Stem);
        Add(words, "Form", row.HebrewForm);
        Add(words, "Tempus", row.Tense);
        Add(words, "Diathese", row.Voice);
        Add(words, "Modus", row.Mood);
        Add(words, "Person", row.Person);
        Add(words, "Kasus", row.Case);
        Add(words, "Numerus", row.Number);
        Add(words, "Geschlecht", row.Gender);
        Add(words, "Steigerung", row.Degree);
        Add(words, "Status", row.State);

        var label = words.Count == 0 ? row.Code : string.Join(' ', words);

        return row.Suffix.Length == 0 ? label : $"{label}, Suffix {row.Suffix}";
    }

    private static void Add(List<string> words, string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        words.Add(ByKey.TryGetValue(key, out var values) && values.TryGetValue(value, out var de) ? de : value);
    }
}
