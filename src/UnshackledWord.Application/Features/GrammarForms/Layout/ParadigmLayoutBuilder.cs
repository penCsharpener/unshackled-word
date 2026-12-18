using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms.Layout;

/// <summary>Turns the stored rows of one lemma into sections, tables, rows and cells (roadmap 0037.3); the grammar knowledge (which rows exist, their order) lives here, the frontend only renders.</summary>
public static class ParadigmLayoutBuilder
{
    public const string FiniteSectionId = "finite";

    private static readonly string[] Moods = [MorphologyKey.Indicative, MorphologyKey.Subjunctive, MorphologyKey.Optative];
    private static readonly string[] Voices = [MorphologyKey.Active, MorphologyKey.Middle, MorphologyKey.Passive, MorphologyKey.MiddleOrPassive];
    private static readonly string[] Tenses =
        [MorphologyKey.Present, MorphologyKey.Imperfect, MorphologyKey.Future, MorphologyKey.Aorist, MorphologyKey.Perfect, MorphologyKey.Pluperfect, MorphologyKey.FuturePerfect];
    private static readonly string[] Persons = [MorphologyKey.First, MorphologyKey.Second, MorphologyKey.Third];
    private static readonly string[] Numbers = [MorphologyKey.Singular, MorphologyKey.Plural];

    public static IReadOnlyList<ParadigmSection> Build(IReadOnlyList<LemmaFormInfo> rows)
    {
        var sections = new List<ParadigmSection>();
        var finite = BuildFinite(rows.Where(r => r.ParadigmGroup == ParadigmGroup.Finite).ToList());
        if (finite is not null)
        {
            sections.Add(finite);
        }

        // next: 0037.3b (imperative, infinitive, participle, nominal, pronoun, article, indeclinable)
        return sections;
    }

    /// <summary>One table per mood × voice that has forms; tense columns only for tenses found; rows 1sg…3pl always.</summary>
    private static ParadigmSection? BuildFinite(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        foreach (var mood in Moods)
        {
            foreach (var voice in Voices)
            {
                var group = rows.Where(r => r.Mood == mood && r.Voice == voice).ToList();
                var tenses = Tenses.Where(t => group.Any(r => r.Tense == t)).ToList();
                if (tenses.Count == 0)
                {
                    continue;
                }

                var columns = tenses.Select(t => new ParadigmColumn(t, $"tense.{t}")).ToList();
                var tableRows = new List<ParadigmRow>();
                foreach (var number in Numbers)
                {
                    foreach (var person in Persons)
                    {
                        var cells = tenses.Select(t => new ParadigmCell(t, [.. group
                            .Where(r => r.Tense == t && r.Person == person && r.Number == number)
                            .OrderByDescending(r => r.Occurrences)
                            .ThenBy(r => r.Code, StringComparer.Ordinal)
                            .Select(r => new ParadigmCellForm(r.Code, r.Form, r.Spellings, r.Occurrences, r.Corpus, r.Status))])).ToList();
                        tableRows.Add(new ParadigmRow($"{person}.{number}", [$"person.{person}", $"number.{number}"], cells));
                    }
                }

                tables.Add(new ParadigmTable($"{ParadigmGroup.Finite}.{mood}.{voice}", [$"mood.{mood}", $"voice.{voice}"], columns, tableRows));
            }
        }

        return tables.Count == 0 ? null : new ParadigmSection(FiniteSectionId, "section.finite", tables);
    }
}
