using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Features.GrammarForms.Layout;

/// <summary>
/// Hebrew/Aramaic layouts (roadmap 0037.5, 04-paradigms.md): finite forms and imperatives per stem (PGN rows × conjugation columns), infinitives and
/// participles per stem, nouns and adjectives (state rows × number columns), suffixed verbal and nominal forms (suffix rows), and single forms for the rest.
/// Labels are language-neutral keys: <c>stem.*</c>, <c>hebrewForm.*</c>, <c>state.*</c>, <c>pgn.*</c>, <c>suffix.*</c>, <c>number.*</c>, <c>gender.*</c>.
/// The Aramaic stems use the same keys (Qal = Peal, Piel = Pael, Hiphil = Haphel), the frontend labels them by the group's language.
/// </summary>
public static partial class ParadigmLayoutBuilder
{
    public const string SuffixedVerbSectionId = "suffixedVerb";
    public const string SuffixedNominalSectionId = "suffixedNominal";

    private static readonly string[] HebrewStems =
    [
        MorphologyKey.Qal, MorphologyKey.Niphal, MorphologyKey.Piel, MorphologyKey.Pual, MorphologyKey.Hiphil, MorphologyKey.Hophal, MorphologyKey.Hithpael, MorphologyKey.Other,
    ];

    private static readonly string[] FiniteForms =
    [
        MorphologyKey.Perfect, MorphologyKey.Imperfect, MorphologyKey.SequentialImperfect, MorphologyKey.SequentialPerfect, MorphologyKey.Cohortative, MorphologyKey.Jussive,
        MorphologyKey.Imperative,
    ];

    private static readonly string[] VerbalForms =
    [
        .. FiniteForms, MorphologyKey.InfinitiveConstruct, MorphologyKey.InfinitiveAbsolute, MorphologyKey.ParticipleActive, MorphologyKey.ParticiplePassive,
    ];

    /// <summary>3ms 3fs 2ms 2fs 1cs, then 3mp 3fp 2mp 2fp 1cp (04-paradigms.md).</summary>
    private static readonly string[] FinitePgn = ["3ms", "3fs", "2ms", "2fs", "1cs", "3mp", "3fp", "2mp", "2fp", "1cp"];

    private static readonly string[] SuffixPgn = ["1cs", "2ms", "2fs", "3ms", "3fs", "1cp", "2mp", "2fp", "3mp", "3fp"];
    private static readonly string[] ParticiplePgn = ["ms", "fs", "mp", "fp"];
    private static readonly string[] HebrewStates = [MorphologyKey.Absolute, MorphologyKey.Construct, MorphologyKey.Determined];
    private static readonly string[] HebrewNumbers = [MorphologyKey.Singular, MorphologyKey.Plural, MorphologyKey.Dual];
    private static readonly string[] HebrewGenders = [MorphologyKey.Masculine, MorphologyKey.Feminine, MorphologyKey.Common];

    private static bool IsHebrew(IReadOnlyList<LemmaFormInfo> rows) => rows.Count > 0 && rows.Any(r => r.Strongs.StartsWith('H'));

    private static IReadOnlyList<ParadigmSection> BuildHebrew(IReadOnlyList<LemmaFormInfo> all)
    {
        var plain = all.Where(r => r.Suffix is null).ToList();
        var suffixed = all.Where(r => r.Suffix is not null).ToList();
        var sections = new List<ParadigmSection>();

        Add(sections, ParadigmGroup.Finite, BuildHebrewFinite(plain.Where(r => r.ParadigmGroup is ParadigmGroup.Finite or ParadigmGroup.Imperative).ToList()));
        Add(sections, ParadigmGroup.Infinitive, BuildHebrewInfinitive(plain.Where(r => r.ParadigmGroup == ParadigmGroup.Infinitive).ToList()));
        Add(sections, ParadigmGroup.Participle, BuildHebrewParticiple(plain.Where(r => r.ParadigmGroup == ParadigmGroup.Participle).ToList()));
        Add(sections, SuffixedVerbSectionId, BuildSuffixedVerbs(suffixed.Where(r => r.Stem is not null).ToList()));
        Add(sections, ParadigmGroup.Nominal, BuildHebrewNominal(plain.Where(r => r.ParadigmGroup == ParadigmGroup.Nominal).ToList()));
        Add(sections, SuffixedNominalSectionId, BuildSuffixedNominal(suffixed.Where(r => r.ParadigmGroup == ParadigmGroup.Nominal).ToList()));
        Add(sections, ParadigmGroup.Indeclinable, BuildIndeclinable(all.Where(r => r.ParadigmGroup == ParadigmGroup.Indeclinable).ToList()));
        return sections;
    }

    /// <summary>One table per stem; rows the ten PGN slots (plus found extras such as 3cp), columns the conjugations found, imperatives included.</summary>
    private static List<ParadigmTable> BuildHebrewFinite(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        foreach (var stem in StemsOf(rows))
        {
            var group = rows.Where(r => r.Stem == stem).ToList();
            var columns = FiniteForms.Where(f => group.Any(r => r.HebrewForm == f)).ToList();
            if (columns.Count == 0)
            {
                continue;
            }

            var pgn = SlotsOf(FinitePgn, group.Select(r => Pgn(r.Person, r.Gender, r.Number)), PersonOrder);
            tables.Add(new ParadigmTable($"{ParadigmGroup.Finite}.{stem}", [$"stem.{stem}"],
                [.. columns.Select(c => new ParadigmColumn(c, $"hebrewForm.{c}"))],
                [.. pgn.Select(p => new ParadigmRow(p, [$"pgn.{p}"],
                    [.. columns.Select(c => new ParadigmCell(c, Forms(group.Where(r => r.HebrewForm == c && Pgn(r.Person, r.Gender, r.Number) == p))))]))]));
        }

        return tables;
    }

    /// <summary>One table per stem; rows construct and absolute, one column.</summary>
    private static List<ParadigmTable> BuildHebrewInfinitive(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        string[] kinds = [MorphologyKey.InfinitiveConstruct, MorphologyKey.InfinitiveAbsolute];
        foreach (var stem in StemsOf(rows))
        {
            var group = rows.Where(r => r.Stem == stem).ToList();
            tables.Add(new ParadigmTable($"{ParadigmGroup.Infinitive}.{stem}", [$"stem.{stem}"], [new ParadigmColumn("form", "paradigm.form")],
                [.. kinds.Select(k => new ParadigmRow(k, [$"hebrewForm.{k}"], [new ParadigmCell("form", Forms(group.Where(r => r.HebrewForm == k)))]))]));
        }

        return tables;
    }

    /// <summary>One table per stem; rows active and passive, columns ms fs mp fp (the state is a marker on the form).</summary>
    private static List<ParadigmTable> BuildHebrewParticiple(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        string[] kinds = [MorphologyKey.ParticipleActive, MorphologyKey.ParticiplePassive];
        foreach (var stem in StemsOf(rows))
        {
            var group = rows.Where(r => r.Stem == stem).ToList();
            var columns = SlotsOf(ParticiplePgn, group.Select(r => GenderNumber(r.Gender, r.Number)), GenderNumberOrder);
            tables.Add(new ParadigmTable($"{ParadigmGroup.Participle}.{stem}", [$"stem.{stem}"],
                [.. columns.Select(c => new ParadigmColumn(c, $"pgn.{c}"))],
                [.. kinds.Select(k => new ParadigmRow(k, [$"hebrewForm.{k}"],
                    [.. columns.Select(c => new ParadigmCell(c, Forms(group.Where(r => r.HebrewForm == k && GenderNumber(r.Gender, r.Number) == c))))]))]));
        }

        return tables;
    }

    /// <summary>Per stem: rows the suffixes (1cs … 3fp), columns the conjugation, infinitive or participle the suffix is attached to; the verb's own PGN is in the form's code.</summary>
    private static List<ParadigmTable> BuildSuffixedVerbs(List<LemmaFormInfo> rows)
    {
        var tables = new List<ParadigmTable>();
        foreach (var stem in StemsOf(rows))
        {
            var group = rows.Where(r => r.Stem == stem).ToList();
            var columns = VerbalForms.Where(f => group.Any(r => r.HebrewForm == f)).ToList();
            if (columns.Count == 0)
            {
                continue;
            }

            var suffixes = SlotsOf(SuffixPgn, group.Select(r => r.Suffix), PersonOrder);
            tables.Add(new ParadigmTable($"{SuffixedVerbSectionId}.{stem}", [$"stem.{stem}"],
                [.. columns.Select(c => new ParadigmColumn(c, $"hebrewForm.{c}"))],
                [.. suffixes.Select(s => new ParadigmRow(s, [$"suffix.{s}"],
                    [.. columns.Select(c => new ParadigmCell(c, Forms(group.Where(r => r.HebrewForm == c && r.Suffix == s))))]))]));
        }

        return tables;
    }

    /// <summary>Nouns and adjectives: rows absolute, construct, determined; columns singular, plural, dual (found only). One table per gender when more than one occurs.</summary>
    private static List<ParadigmTable> BuildHebrewNominal(List<LemmaFormInfo> rows)
    {
        var genders = HebrewGenders.Where(g => rows.Any(r => r.Gender == g)).ToList();
        var split = genders.Count > 1;
        var tables = new List<ParadigmTable>();
        foreach (var gender in split ? genders.Cast<string?>() : new string?[] { null })
        {
            var group = split ? rows.Where(r => r.Gender == gender).ToList() : rows;
            if (group.Count > 0)
            {
                tables.Add(StateNumberTable(split ? $"{ParadigmGroup.Nominal}.{gender}" : ParadigmGroup.Nominal, split ? [$"gender.{gender}"] : [], group));
            }
        }

        return tables;
    }

    private static ParadigmTable StateNumberTable(string id, IReadOnlyList<string> titleKeys, List<LemmaFormInfo> group)
    {
        var numbers = HebrewNumbers.Where(n => n != MorphologyKey.Dual || group.Any(r => r.Number == n)).ToList();
        return new ParadigmTable(id, titleKeys, [.. numbers.Select(n => new ParadigmColumn(n, $"number.{n}"))],
            [.. HebrewStates.Select(s => new ParadigmRow(s, [$"state.{s}"],
                [.. numbers.Select(n => new ParadigmCell(n, Forms(group.Where(r => r.State == s && r.Number == n))))]))]);
    }

    /// <summary>One table: rows the suffixes, columns singular, plural (dual if found) of the host noun.</summary>
    private static List<ParadigmTable> BuildSuffixedNominal(List<LemmaFormInfo> rows)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var numbers = HebrewNumbers.Where(n => n != MorphologyKey.Dual || rows.Any(r => r.Number == n)).ToList();
        var suffixes = SlotsOf(SuffixPgn, rows.Select(r => r.Suffix), PersonOrder);
        return
        [
            new ParadigmTable(SuffixedNominalSectionId, [], [.. numbers.Select(n => new ParadigmColumn(n, $"number.{n}"))],
                [.. suffixes.Select(s => new ParadigmRow(s, [$"suffix.{s}"],
                    [.. numbers.Select(n => new ParadigmCell(n, Forms(rows.Where(r => r.Suffix == s && r.Number == n))))]))]),
        ];
    }

    private static List<string> StemsOf(List<LemmaFormInfo> rows) =>
        [.. HebrewStems.Where(s => rows.Any(r => r.Stem == s))];

    /// <summary>The fixed slots, then slots found in the data but not in the fixed list (common gender, dual), ordered by <paramref name="order"/>.</summary>
    private static List<string> SlotsOf(string[] fixedSlots, IEnumerable<string?> found, Func<string, string> order) =>
    [
        .. fixedSlots,
        .. found.Where(f => f is not null && !fixedSlots.Contains(f)).Select(f => f!).Distinct().OrderBy(order, StringComparer.Ordinal),
    ];

    /// <summary>Person descending (3, 2, 1), then number, then gender: "3cp" after "3fp".</summary>
    private static string PersonOrder(string pgn) => $"{(char)('9' - (pgn[0] - '0'))}{pgn[^1]}{pgn[1]}";

    private static string GenderNumberOrder(string pgn) => $"{pgn[1]}{pgn[0]}";

    private static string? Pgn(string? person, string? gender, string? number)
    {
        var pn = person switch { MorphologyKey.First => "1", MorphologyKey.Second => "2", MorphologyKey.Third => "3", _ => null };
        var gn = GenderNumber(gender, number);
        return pn is null || gn is null ? null : pn + gn;
    }

    private static string? GenderNumber(string? gender, string? number)
    {
        var g = gender switch { MorphologyKey.Masculine => "m", MorphologyKey.Feminine => "f", MorphologyKey.Common => "c", _ => null };
        var n = number switch { MorphologyKey.Singular => "s", MorphologyKey.Plural => "p", MorphologyKey.Dual => "d", _ => null };
        return g is null || n is null ? null : g + n;
    }
}
