using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.Layout;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class ParadigmLayoutBuilderGreekTests
{
    private static LemmaFormInfo R(
        string group, string code, string form, string? tense = null, string? voice = null, string? mood = null, string? person = null,
        string? number = null, string? gender = null, string? @case = null, string? degree = null, int occ = 1) =>
        new(group, code, "G0000", "nt", "confirmed", tense, voice, mood, person, number, gender, @case, degree, null, null, null, null, form, form, [form], occ);

    private static ParadigmTable Table(IReadOnlyList<ParadigmSection> sections, string sectionId, string tableId) =>
        sections.Single(s => s.Id == sectionId).Tables.Single(t => t.Id == tableId);

    private static string?[] Cell(ParadigmTable t, string rowKey, string columnKey) =>
        [.. t.Rows.Single(r => r.RowKey == rowKey).Cells.Single(c => c.ColumnKey == columnKey).Forms.Select(f => f.Form)];

    [Fact]
    public void Imperative_ListsAllFourRows_OnlyFilledOnesHaveForms()
    {
        var rows = new[]
        {
            R("imperative", "V-PAM-2S", "λῦε", "present", "active", "imperative", "second", "singular"),
            R("imperative", "V-AAM-2P", "λύσατε", "aorist", "active", "imperative", "second", "plural"),
        };

        var table = Table(ParadigmLayoutBuilder.Build(rows), "imperative", "imperative.active");

        table.Rows.Select(r => r.RowKey).ShouldBe(["second.singular", "third.singular", "second.plural", "third.plural"]);
        table.Columns.Select(c => c.Key).ShouldBe(["present", "aorist"]);
        Cell(table, "second.singular", "present").ShouldBe(["λῦε"]);
        Cell(table, "third.singular", "present").ShouldBeEmpty();
        Cell(table, "second.plural", "aorist").ShouldBe(["λύσατε"]);
    }

    [Fact]
    public void Infinitive_IsOneTable_VoiceRows_TenseColumns()
    {
        var rows = new[]
        {
            R("infinitive", "V-PAN", "λύειν", "present", "active", "infinitive"),
            R("infinitive", "V-APN", "λυθῆναι", "aorist", "passive", "infinitive"),
        };

        var table = Table(ParadigmLayoutBuilder.Build(rows), "infinitive", "infinitive");

        table.Rows.Select(r => r.RowKey).ShouldBe(["active", "middle", "passive"]);
        table.Columns.Select(c => c.Key).ShouldBe(["present", "aorist"]);
        Cell(table, "active", "present").ShouldBe(["λύειν"]);
        Cell(table, "passive", "aorist").ShouldBe(["λυθῆναι"]);
    }

    [Fact]
    public void Participle_SplitsByTenseAndVoice_WithCaseRowsAndSixColumns()
    {
        var rows = new[]
        {
            R("participle", "V-AAP-NSM", "λύσας", "aorist", "active", "participle", null, "singular", "masculine", "nominative"),
            R("participle", "V-PAP-GPF", "λυουσῶν", "present", "active", "participle", null, "plural", "feminine", "genitive"),
            R("participle", "V-RPP-NSN", "λελυμένον", "perfect", "middleOrPassive", "participle", null, "singular", "neuter", "nominative"),
        };

        var sections = ParadigmLayoutBuilder.Build(rows);

        sections.Single().Tables.Select(t => t.Id).ShouldBe(["participle.present.active", "participle.aorist.active", "participle.perfect.middleOrPassive"]);
        var table = Table(sections, "participle", "participle.aorist.active");
        table.Rows.Select(r => r.RowKey).ShouldBe(["nominative", "genitive", "dative", "accusative", "vocative"]);
        table.Columns.Select(c => c.Key).ShouldBe(
            ["singular.masculine", "singular.feminine", "singular.neuter", "plural.masculine", "plural.feminine", "plural.neuter"]);
        Cell(table, "nominative", "singular.masculine").ShouldBe(["λύσας"]);
        Cell(table, "genitive", "singular.masculine").ShouldBeEmpty();
    }

    [Fact]
    public void Article_YieldsOneTable_FiveCasesBySixColumns()
    {
        var rows = new[]
        {
            R("article", "T-NSM", "ὁ", number: "singular", gender: "masculine", @case: "nominative", occ: 100),
            R("article", "T-ASF", "τήν", number: "singular", gender: "feminine", @case: "accusative"),
            R("article", "T-GPN", "τῶν", number: "plural", gender: "neuter", @case: "genitive"),
        };

        var section = ParadigmLayoutBuilder.Build(rows).Single();

        section.Id.ShouldBe("article");
        var table = section.Tables.ShouldHaveSingleItem();
        table.Id.ShouldBe("article.positive");
        table.TitleKeys.ShouldBeEmpty();
        table.Rows.Count.ShouldBe(5);
        table.Columns.Count.ShouldBe(6);
        table.Rows.ShouldAllBe(r => r.Cells.Count == 6);
        Cell(table, "nominative", "singular.masculine").ShouldBe(["ὁ"]);
        Cell(table, "accusative", "singular.feminine").ShouldBe(["τήν"]);
        Cell(table, "genitive", "plural.neuter").ShouldBe(["τῶν"]);
    }

    [Fact]
    public void Adjective_HasComparativeTable_OnlyWhenOneOccurs()
    {
        var positive = R("nominal", "A-NSM", "ἀγαθός", number: "singular", gender: "masculine", @case: "nominative");
        var comparative = R("nominal", "A-NSM-C", "κρείσσων", number: "singular", gender: "masculine", @case: "nominative", degree: "comparative");

        var without = ParadigmLayoutBuilder.Build([positive], "adjective").Single().Tables;
        var with = ParadigmLayoutBuilder.Build([positive, comparative], "adjective").Single().Tables;

        without.Select(t => t.Id).ShouldBe(["nominal.positive"]);
        with.Select(t => t.Id).ShouldBe(["nominal.positive", "nominal.comparative"]);
        with[1].TitleKeys.ShouldBe(["degree.comparative"]);
        Cell(with[1], "nominative", "singular.masculine").ShouldBe(["κρείσσων"]);
    }

    [Fact]
    public void Noun_IsCaseByNumber()
    {
        var rows = new[]
        {
            R("nominal", "N-NSM", "λόγος", number: "singular", gender: "masculine", @case: "nominative"),
            R("nominal", "N-GPM", "λόγων", number: "plural", gender: "masculine", @case: "genitive"),
        };

        var table = Table(ParadigmLayoutBuilder.Build(rows, "noun"), "nominal", "nominal");

        table.Columns.Select(c => c.Key).ShouldBe(["singular", "plural"]);
        table.Rows.Count.ShouldBe(5);
        Cell(table, "nominative", "singular").ShouldBe(["λόγος"]);
        Cell(table, "genitive", "plural").ShouldBe(["λόγων"]);
    }

    [Fact]
    public void PersonalPronoun_OneTablePerPerson()
    {
        var rows = new[]
        {
            R("pronoun", "P-1NS", "ἐγώ", person: "first", number: "singular", @case: "nominative"),
            R("pronoun", "P-2DP", "ὑμῖν", person: "second", number: "plural", @case: "dative"),
        };

        var sections = ParadigmLayoutBuilder.Build(rows);

        sections.Single().Tables.Select(t => t.Id).ShouldBe(["pronoun.first", "pronoun.second"]);
        Cell(Table(sections, "pronoun", "pronoun.second"), "dative", "plural").ShouldBe(["ὑμῖν"]);
    }

    [Fact]
    public void DemonstrativePronoun_UsesThreeGenders()
    {
        var rows = new[] { R("pronoun", "D-NSM", "οὗτος", number: "singular", gender: "masculine", @case: "nominative") };

        var table = Table(ParadigmLayoutBuilder.Build(rows), "pronoun", "pronoun.positive");

        table.Columns.Count.ShouldBe(6);
        Cell(table, "nominative", "singular.masculine").ShouldBe(["οὗτος"]);
    }

    [Fact]
    public void Indeclinable_OneRowPerForm()
    {
        var rows = new[]
        {
            R("indeclinable", "CONJ", "καί", occ: 9000),
            R("indeclinable", "CONJ", "κἄν", occ: 3),
        };

        var table = ParadigmLayoutBuilder.Build(rows).Single().Tables.ShouldHaveSingleItem();

        table.Columns.Select(c => c.Key).ShouldBe(["form"]);
        table.Rows.Count.ShouldBe(2);
        table.Rows[0].Cells.Single().Forms.Single().Form.ShouldBe("καί");
    }

    [Fact]
    public void Deponent_IsFlaggedByVoiceLetter_NotForNormalVerbs()
    {
        var deponent = R("finite", "V-FDI-1S", "ἐλεύσομαι", "future", "middle", "indicative", "first", "singular");
        var normal = R("finite", "V-PAI-1S", "λύω", "present", "active", "indicative", "first", "singular");

        var sections = ParadigmLayoutBuilder.Build([deponent, normal]);

        Table(sections, "finite", "finite.indicative.middle").Deponent.ShouldBeTrue();
        Table(sections, "finite", "finite.indicative.active").Deponent.ShouldBeFalse();
    }

    [Fact]
    public void Sections_FollowFixedOrder()
    {
        var rows = new[]
        {
            R("indeclinable", "ADV", "οὕτως"),
            R("finite", "V-PAI-1S", "λύω", "present", "active", "indicative", "first", "singular"),
            R("infinitive", "V-PAN", "λύειν", "present", "active", "infinitive"),
        };

        ParadigmLayoutBuilder.Build(rows).Select(s => s.Id).ShouldBe(["finite", "infinitive", "indeclinable"]);
    }
}
