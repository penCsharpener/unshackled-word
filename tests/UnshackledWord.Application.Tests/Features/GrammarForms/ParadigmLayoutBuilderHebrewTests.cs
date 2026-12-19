using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.Layout;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class ParadigmLayoutBuilderHebrewTests
{
    private static LemmaFormInfo ToInfo(LemmaFormRow r) => new(
        r.ParadigmGroup, r.Code, r.Strongs, r.Corpus, r.Status, r.Keys.Tense, r.Keys.Voice, r.Keys.Mood, r.Keys.Person, r.Keys.Number, r.Keys.Gender, r.Keys.Case,
        r.Keys.Degree, r.Keys.Stem, r.Keys.HebrewForm, r.Keys.State, r.Suffix, r.Form, r.FormKey, [.. r.Spellings], r.Occurrences);

    private static IReadOnlyList<ParadigmSection> Layout(params HebrewWordFormSource[] sources)
    {
        var build = HebrewFormsBuilder.Build(sources, HebrewFormsBuilderTests.Lexicon);
        return ParadigmLayoutBuilder.Build([.. build.Forms.Select(ToInfo)], build.Groups.First().PartOfSpeech);
    }

    private static ParadigmTable Table(IReadOnlyList<ParadigmSection> sections, string sectionId, string tableId) =>
        sections.Single(s => s.Id == sectionId).Tables.Single(t => t.Id == tableId);

    private static string[] Cell(ParadigmTable t, string rowKey, string columnKey) =>
        [.. t.Rows.Single(r => r.RowKey == rowKey).Cells.Single(c => c.ColumnKey == columnKey).Forms.Select(f => f.Form)];

    private static readonly HebrewWordFormSource[] Qum =
    [
        new("H9001/{H6965B}", "Hc/Vqw3ms", "וַ/יָּ֣קָם", 90),
        new("{H6965B}", "HVqp3ms", "קָ֥ם", 80),
        new("{H6965B}", "HVqp3fs", "קָמָ֖ה", 20),
        new("H9001/{H6965B}", "Hc/Vqw3mp", "וַ/יָּקֻ֛מוּ", 60),
        new("{H6965B}", "HVqv2ms", "ק֚וּם", 30),
        new("{H6965B}", "HVqrmsa", "קָ֣ם", 12),
        new("{H6965B}", "HVqc", "קוּם", 8),
        new("{H6965I}", "HVhp3ms", "הֵקִ֥ים", 40),
        new("H9001/{H6965I}", "Hc/Vhw3ms", "וַ/יָּ֣קֶם", 25),
        new("{H6965I}", "HVha", "הָקֵ֣ם", 3),
    ];

    [Fact]
    public void Qum_ShowsQalAndHiphilTables_WithWayyiqtol3msAndNoPrefix()
    {
        var sections = Layout(Qum);

        var finite = sections.Single(s => s.Id == "finite");
        finite.Tables.Select(t => t.Id).ShouldBe(["finite.qal", "finite.hiphil"]);
        finite.Tables.Select(t => t.TitleKeys.Single()).ShouldBe(["stem.qal", "stem.hiphil"]);

        var qal = Table(sections, "finite", "finite.qal");
        qal.Rows.Select(r => r.RowKey).ShouldBe(["3ms", "3fs", "2ms", "2fs", "1cs", "3mp", "3fp", "2mp", "2fp", "1cp"]);
        qal.Columns.Select(c => c.Key).ShouldBe(["perfect", MorphologyKey.SequentialImperfect, MorphologyKey.Imperative]);
        qal.Columns.Select(c => c.LabelKey).ShouldBe(["hebrewForm.perfect", "hebrewForm.sequentialImperfect", "hebrewForm.imperative"]);
        Cell(qal, "3ms", MorphologyKey.SequentialImperfect).ShouldBe([HebrewFormsBuilderTests.N("יָּקָם")]);
        Cell(qal, "3ms", "perfect").ShouldBe([HebrewFormsBuilderTests.N("קָם")]);
        Cell(qal, "3mp", MorphologyKey.SequentialImperfect).ShouldBe([HebrewFormsBuilderTests.N("יָּקֻמוּ")]);
        Cell(qal, "2ms", MorphologyKey.Imperative).ShouldBe([HebrewFormsBuilderTests.N("קוּם")]);
        Cell(qal, "1cs", "perfect").ShouldBeEmpty();

        var hiphil = Table(sections, "finite", "finite.hiphil");
        Cell(hiphil, "3ms", "perfect").ShouldBe([HebrewFormsBuilderTests.N("הֵקִים")]);

        sections.SelectMany(s => s.Tables).SelectMany(t => t.Rows).SelectMany(r => r.Cells).SelectMany(c => c.Forms)
            .ShouldAllBe(f => !f.Form.StartsWith("וַ") && !f.Form.StartsWith("ו"));
    }

    [Fact]
    public void Qum_InfinitivesAndParticiples_PerStem()
    {
        var sections = Layout(Qum);

        var qalInf = Table(sections, "infinitive", "infinitive.qal");
        qalInf.Rows.Select(r => r.RowKey).ShouldBe([MorphologyKey.InfinitiveConstruct, MorphologyKey.InfinitiveAbsolute]);
        Cell(qalInf, MorphologyKey.InfinitiveConstruct, "form").ShouldBe([HebrewFormsBuilderTests.N("קוּם")]);
        Cell(Table(sections, "infinitive", "infinitive.hiphil"), MorphologyKey.InfinitiveAbsolute, "form").ShouldBe([HebrewFormsBuilderTests.N("הָקֵם")]);

        var part = Table(sections, "participle", "participle.qal");
        part.Columns.Select(c => c.Key).ShouldBe(["ms", "fs", "mp", "fp"]);
        Cell(part, MorphologyKey.ParticipleActive, "ms").ShouldBe([HebrewFormsBuilderTests.N("קָם")]);
        part.Rows.Single(r => r.RowKey == MorphologyKey.ParticipleActive).Cells.Single(c => c.ColumnKey == "ms").Forms.Single().State.ShouldBe(MorphologyKey.Absolute);
        Cell(part, MorphologyKey.ParticiplePassive, "ms").ShouldBeEmpty();
    }

    [Fact]
    public void Noun_StateRowsAndNumberColumns_AndSuffixTable()
    {
        var sections = Layout(
            new HebrewWordFormSource("{H0802G}", "HNcfsa", "אִשָּׁ֑ה", 300),
            new HebrewWordFormSource("{H0802G}", "HNcfsc", "אֵ֣שֶׁת", 120),
            new HebrewWordFormSource("{H0802G}", "HNcfpa", "נָשִׁים", 100),
            new HebrewWordFormSource("{H0802G}/H9023", "HNcfsc/Sp3ms", "אִשְׁתּ/וֹ\\׃", 40),
            new HebrewWordFormSource("{H0802G}/H9034", "HNcfsc/Sp3fs", "אִשְׁתּ/ָּה", 3));

        var nominal = Table(sections, "nominal", "nominal");
        nominal.Rows.Select(r => r.RowKey).ShouldBe(["absolute", "construct", "determined"]);
        nominal.Columns.Select(c => c.Key).ShouldBe(["singular", "plural"]);
        Cell(nominal, "absolute", "singular").ShouldBe([HebrewFormsBuilderTests.N("אִשָּׁה")]);
        Cell(nominal, "construct", "singular").ShouldBe([HebrewFormsBuilderTests.N("אֵשֶׁת")]);
        Cell(nominal, "absolute", "plural").ShouldBe([HebrewFormsBuilderTests.N("נָשִׁים")]);
        nominal.Rows.SelectMany(r => r.Cells).SelectMany(c => c.Forms).ShouldAllBe(f => f.Suffix == null);

        var suffixed = Table(sections, ParadigmLayoutBuilder.SuffixedNominalSectionId, ParadigmLayoutBuilder.SuffixedNominalSectionId);
        suffixed.Rows.Select(r => r.RowKey).ShouldBe(["1cs", "2ms", "2fs", "3ms", "3fs", "1cp", "2mp", "2fp", "3mp", "3fp"]);
        suffixed.Rows.Single(r => r.RowKey == "3ms").LabelKeys.ShouldBe(["suffix.3ms"]);
        Cell(suffixed, "3ms", "singular").ShouldBe([HebrewFormsBuilderTests.N("אִשְׁתּוֹ")]);
        suffixed.Rows.Single(r => r.RowKey == "3ms").Cells.Single(c => c.ColumnKey == "singular").Forms.Single().Suffix.ShouldBe("3ms");
    }

    [Fact]
    public void SuffixedVerb_HasOwnTable_PerStem()
    {
        var sections = Layout(
            new HebrewWordFormSource("{H0559A}", "HVqp3ms", "אָמַר", 500),
            new HebrewWordFormSource("{H0559A}/H9023", "HVqp3ms/Sp3ms", "אֲמָר/וֹ", 2));

        sections.Single(s => s.Id == "finite").Tables.ShouldHaveSingleItem();
        var table = Table(sections, ParadigmLayoutBuilder.SuffixedVerbSectionId, "suffixedVerb.qal");
        table.Columns.Select(c => c.Key).ShouldBe(["perfect"]);
        Cell(table, "3ms", "perfect").ShouldBe([HebrewFormsBuilderTests.N("אֲמָרוֹ")]);
    }

    [Fact]
    public void AramaicParticiple_UsesTheSameLayout()
    {
        var sections = Layout(new HebrewWordFormSource("{H6032}", "AVqrmsa", "עָנֵ֤ה", 10));

        Table(sections, "participle", "participle.qal").Rows.Single(r => r.RowKey == MorphologyKey.ParticipleActive)
            .Cells.Single(c => c.ColumnKey == "ms").Forms.Single().Form.ShouldBe(HebrewFormsBuilderTests.N("עָנֵה"));
    }

    [Fact]
    public void Pronoun_GoesIntoTheSingleFormTable()
    {
        var sections = Layout(new HebrewWordFormSource("{H0413}", "HPp3ms", "אֵלָ֔יו", 1));

        sections.Single().Id.ShouldBe("indeclinable");
    }
}
