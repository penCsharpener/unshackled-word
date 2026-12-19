using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms.Layout;

/// <summary>
/// Turns the stored rows of one lemma into sections, tables, rows and cells (roadmap 0037.3); the grammar knowledge (which rows exist, their order) lives here, the frontend only renders.
/// A table appears only when a form fills it, a tense column only when a form has it, rows always list every slot of the table.
/// Section ids equal the <see cref="ParadigmGroup"/> names; table ids are <c>{section}.{key}.{key}</c>.
/// </summary>
public static partial class ParadigmLayoutBuilder
{
    public const string FiniteSectionId = ParadigmGroup.Finite;

    private static readonly string[] Moods = [MorphologyKey.Indicative, MorphologyKey.Subjunctive, MorphologyKey.Optative];
    private static readonly string[] Voices = [MorphologyKey.Active, MorphologyKey.Middle, MorphologyKey.Passive, MorphologyKey.MiddleOrPassive];
    private static readonly string[] Tenses =
        [MorphologyKey.Present, MorphologyKey.Imperfect, MorphologyKey.Future, MorphologyKey.Aorist, MorphologyKey.Perfect, MorphologyKey.Pluperfect, MorphologyKey.FuturePerfect];
    private static readonly string[] Persons = [MorphologyKey.First, MorphologyKey.Second, MorphologyKey.Third];
    private static readonly string[] Numbers = [MorphologyKey.Singular, MorphologyKey.Plural];
    private static readonly string[] Cases = [MorphologyKey.Nominative, MorphologyKey.Genitive, MorphologyKey.Dative, MorphologyKey.Accusative, MorphologyKey.Vocative];
    private static readonly string[] Genders = [MorphologyKey.Masculine, MorphologyKey.Feminine, MorphologyKey.Neuter];
    private static readonly string[] Degrees = ["positive", MorphologyKey.Comparative, MorphologyKey.Superlative];
    private static readonly string[] ImperativeRows = [$"{MorphologyKey.Second}.{MorphologyKey.Singular}", $"{MorphologyKey.Third}.{MorphologyKey.Singular}", $"{MorphologyKey.Second}.{MorphologyKey.Plural}", $"{MorphologyKey.Third}.{MorphologyKey.Plural}"];

    /// <param name="rows">All <c>LemmaForms</c> rows of one lemma group.</param>
    /// <param name="partOfSpeech">The group's part of speech; tells nouns (case × number) from adjectives (three genders) in the nominal family. Inferred from the rows when null.</param>
    public static IReadOnlyList<ParadigmSection> Build(IReadOnlyList<LemmaFormInfo> rows, string? partOfSpeech = null)
    {
        if (IsHebrew(rows))
        {
            return BuildHebrew(rows);
        }

        var sections = new List<ParadigmSection>();
        Add(sections, ParadigmGroup.Finite, BuildFinite(Of(rows, ParadigmGroup.Finite)));
        Add(sections, ParadigmGroup.Imperative, BuildImperative(Of(rows, ParadigmGroup.Imperative)));
        Add(sections, ParadigmGroup.Infinitive, BuildInfinitive(Of(rows, ParadigmGroup.Infinitive)));
        Add(sections, ParadigmGroup.Participle, BuildParticiple(Of(rows, ParadigmGroup.Participle)));
        Add(sections, ParadigmGroup.Nominal, BuildNominal(Of(rows, ParadigmGroup.Nominal), partOfSpeech));
        Add(sections, ParadigmGroup.Pronoun, BuildPronoun(Of(rows, ParadigmGroup.Pronoun)));
        Add(sections, ParadigmGroup.Article, BuildThreeGenders(ParadigmGroup.Article, Of(rows, ParadigmGroup.Article), withDegrees: false));
        Add(sections, ParadigmGroup.Indeclinable, BuildIndeclinable(Of(rows, ParadigmGroup.Indeclinable)));
        return sections;
    }

    private static List<LemmaFormInfo> Of(IReadOnlyList<LemmaFormInfo> rows, string group) => [.. rows.Where(r => r.ParadigmGroup == group)];

    private static void Add(List<ParadigmSection> sections, string id, List<ParadigmTable> tables)
    {
        if (tables.Count > 0)
        {
            sections.Add(new ParadigmSection(id, $"section.{id}", tables));
        }
    }

    /// <summary>One table per mood × voice; tense columns only for tenses found; rows 1sg…3pl always.</summary>
    private static List<ParadigmTable> BuildFinite(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        foreach (var mood in Moods)
        {
            foreach (var voice in Voices)
            {
                var group = rows.Where(r => r.Mood == mood && r.Voice == voice).ToList();
                var rowKeys = Numbers.SelectMany(n => Persons.Select(p => (Key: $"{p}.{n}", Labels: new[] { $"person.{p}", $"number.{n}" }, Person: p, Number: n)));
                var table = TenseTable($"{ParadigmGroup.Finite}.{mood}.{voice}", [$"mood.{mood}", $"voice.{voice}"], group,
                    rowKeys.Select(k => (k.Key, (IReadOnlyList<string>)k.Labels, (Func<LemmaFormInfo, bool>)(r => r.Person == k.Person && r.Number == k.Number))).ToList());
                if (table is not null)
                {
                    tables.Add(table);
                }
            }
        }

        return tables;
    }

    /// <summary>One table per voice; rows 2sg 3sg 2pl 3pl; tense columns found.</summary>
    private static List<ParadigmTable> BuildImperative(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        foreach (var voice in Voices)
        {
            var group = rows.Where(r => r.Voice == voice).ToList();
            var rowDefs = ImperativeRows.Select(k =>
            {
                var parts = k.Split('.');
                return (k, (IReadOnlyList<string>)[$"person.{parts[0]}", $"number.{parts[1]}"], (Func<LemmaFormInfo, bool>)(r => r.Person == parts[0] && r.Number == parts[1]));
            }).ToList();
            var table = TenseTable($"{ParadigmGroup.Imperative}.{voice}", [$"mood.{MorphologyKey.Imperative}", $"voice.{voice}"], group, rowDefs);
            if (table is not null)
            {
                tables.Add(table);
            }
        }

        return tables;
    }

    /// <summary>One table; rows Aktiv, Medium, Passiv (plus "Medium oder Passiv" only when found); tense columns found.</summary>
    private static List<ParadigmTable> BuildInfinitive(List<LemmaFormInfo> rows)
    {
        var voices = Voices.Where(v => v != MorphologyKey.MiddleOrPassive || rows.Any(r => r.Voice == v)).ToList();
        var rowDefs = voices.Select(v => (v, (IReadOnlyList<string>)[$"voice.{v}"], (Func<LemmaFormInfo, bool>)(r => r.Voice == v))).ToList();
        var table = TenseTable(ParadigmGroup.Infinitive, [$"mood.{MorphologyKey.Infinitive}"], rows, rowDefs);
        return table is null ? [] : [table];
    }

    /// <summary>Shared by finite, imperative and infinitive: tense columns found in <paramref name="group"/>, given rows; null without forms.</summary>
    private static ParadigmTable? TenseTable(
        string id, IReadOnlyList<string> titleKeys, List<LemmaFormInfo> group, IReadOnlyList<(string Key, IReadOnlyList<string> Labels, Func<LemmaFormInfo, bool> Match)> rowDefs)
    {
        var tenses = Tenses.Where(t => group.Any(r => r.Tense == t)).ToList();
        if (tenses.Count == 0)
        {
            return null;
        }

        var columns = tenses.Select(t => new ParadigmColumn(t, $"tense.{t}")).ToList();
        var tableRows = rowDefs.Select(def => new ParadigmRow(def.Key, def.Labels,
            [.. tenses.Select(t => new ParadigmCell(t, Forms(group.Where(r => r.Tense == t && def.Match(r)))))])).ToList();
        return new ParadigmTable(id, titleKeys, columns, tableRows, group.Any(IsDeponent));
    }

    /// <summary>One table per tense × voice; rows Nom…Vok; columns Sg m f n · Pl m f n.</summary>
    private static List<ParadigmTable> BuildParticiple(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        foreach (var tense in Tenses)
        {
            foreach (var voice in Voices)
            {
                var group = rows.Where(r => r.Tense == tense && r.Voice == voice).ToList();
                if (group.Count > 0)
                {
                    tables.Add(GenderTable($"{ParadigmGroup.Participle}.{tense}.{voice}", [$"tense.{tense}", $"voice.{voice}"], group));
                }
            }
        }

        return tables;
    }

    /// <summary>Nouns: one case × number table. Adjectives: three genders, one table per degree.</summary>
    private static List<ParadigmTable> BuildNominal(List<LemmaFormInfo> rows, string? partOfSpeech)
    {
        var adjective = partOfSpeech is not null
            ? partOfSpeech == MorphologyKey.Adjective
            : rows.Any(r => r.Degree is not null) || rows.Select(r => r.Gender).Where(g => g is not null).Distinct().Count() > 1;
        return adjective ? BuildThreeGenders(ParadigmGroup.Nominal, rows, withDegrees: true) : CaseNumberTables(ParadigmGroup.Nominal, rows);
    }

    /// <summary>Personal pronouns (a person is set): one table per person, case × number. Other pronouns: three genders, else case × number.</summary>
    private static List<ParadigmTable> BuildPronoun(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        foreach (var person in Persons)
        {
            var group = rows.Where(r => r.Person == person).ToList();
            if (group.Count > 0)
            {
                tables.Add(CaseNumberTable($"{ParadigmGroup.Pronoun}.{person}", [$"person.{person}"], group));
            }
        }

        var rest = rows.Where(r => r.Person is null).ToList();
        var withGender = rest.Where(r => r.Gender is not null).ToList();
        tables.AddRange(BuildThreeGenders(ParadigmGroup.Pronoun, withGender, withDegrees: false));
        tables.AddRange(CaseNumberTables(ParadigmGroup.Pronoun, rest.Where(r => r.Gender is null).ToList()));
        return tables;
    }

    private static List<ParadigmTable> CaseNumberTables(string section, List<LemmaFormInfo> rows) =>
        rows.Count == 0 ? [] : [CaseNumberTable(section, [], rows)];

    /// <summary>Adjective/article/pronoun with genders: one table per degree (article and pronouns have only the positive).</summary>
    private static List<ParadigmTable> BuildThreeGenders(string section, List<LemmaFormInfo> rows, bool withDegrees)
    {
        var tables = new List<ParadigmTable>();
        foreach (var degree in withDegrees ? Degrees : [Degrees[0]])
        {
            var group = rows.Where(r => (r.Degree ?? Degrees[0]) == degree).ToList();
            if (group.Count > 0)
            {
                tables.Add(GenderTable($"{section}.{degree}", withDegrees ? [$"degree.{degree}"] : [], group));
            }
        }

        return tables;
    }

    private static ParadigmTable CaseNumberTable(string id, IReadOnlyList<string> titleKeys, List<LemmaFormInfo> group)
    {
        var columns = Numbers.Select(n => new ParadigmColumn(n, $"number.{n}")).ToList();
        var tableRows = Cases.Select(c => new ParadigmRow(c, [$"case.{c}"],
            [.. Numbers.Select(n => new ParadigmCell(n, Forms(group.Where(r => r.Case == c && r.Number == n))))])).ToList();
        return new ParadigmTable(id, titleKeys, columns, tableRows, group.Any(IsDeponent));
    }

    /// <summary>Rows Nom…Vok, columns Sg m f n · Pl m f n (a "common" gender column only where found).</summary>
    private static ParadigmTable GenderTable(string id, IReadOnlyList<string> titleKeys, List<LemmaFormInfo> group)
    {
        var genders = group.Any(r => r.Gender == MorphologyKey.Common) ? [.. Genders, MorphologyKey.Common] : Genders;
        var columns = Numbers.SelectMany(n => genders.Select(g => new ParadigmColumn($"{n}.{g}", $"pgn.{n}.{g}"))).ToList();
        var tableRows = Cases.Select(c => new ParadigmRow(c, [$"case.{c}"],
            [.. Numbers.SelectMany(n => genders.Select(g => new ParadigmCell($"{n}.{g}", Forms(group.Where(r => r.Case == c && r.Number == n && r.Gender == g)))))])).ToList();
        return new ParadigmTable(id, titleKeys, columns, tableRows, group.Any(IsDeponent));
    }

    /// <summary>One table, one row per form (no grammar slots), most frequent first.</summary>
    private static List<ParadigmTable> BuildIndeclinable(List<LemmaFormInfo> rows)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ordered = rows.OrderByDescending(r => r.Occurrences).ThenBy(r => r.Code, StringComparer.Ordinal).ThenBy(r => r.Form, StringComparer.Ordinal).ToList();
        var tableRows = ordered.Select(r => new ParadigmRow($"{r.Code}:{r.Form}", [], [new ParadigmCell("form", Forms([r]))])).ToList();
        return [new ParadigmTable(ParadigmGroup.Indeclinable, [], [new ParadigmColumn("form", "paradigm.form")], tableRows)];
    }

    private static IReadOnlyList<ParadigmCellForm> Forms(IEnumerable<LemmaFormInfo> rows) =>
    [
        .. rows
            .OrderByDescending(r => r.Occurrences)
            .ThenBy(r => r.Code, StringComparer.Ordinal)
            .Select(r => new ParadigmCellForm(r.Code, r.Form, r.FormKey, r.Spellings, r.Occurrences, r.Corpus, r.Status, r.State, r.Suffix, r.Strongs)),
    ];

    /// <summary>Robinson verb codes carry the voice letter after the tense (<c>V-2ADI-3S</c>): D, O, E, N mark deponents.</summary>
    private static bool IsDeponent(LemmaFormInfo row)
    {
        var parts = row.Code.Split('-');
        if (parts.Length < 2 || parts[0] != "V")
        {
            return false;
        }

        var tv = parts[1].TrimStart('1', '2', '3');
        return tv.Length >= 2 && tv[1] is 'D' or 'O' or 'E' or 'N';
    }
}
