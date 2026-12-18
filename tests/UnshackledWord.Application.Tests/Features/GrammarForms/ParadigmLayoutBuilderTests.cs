using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.Layout;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class ParadigmLayoutBuilderTests
{
    private static LemmaFormInfo Row(string code, string form, string tense, string voice, string mood, string person, string number, int occ = 1) =>
        new(ParadigmGroup.Finite, code, "G3089", "nt", "confirmed", tense, voice, mood, person, number, null, null, null, null, null, null, null, form, form, [form], occ);

    private static readonly LemmaFormInfo[] Lyo =
    [
        Row("V-PAI-3S", "λύει", "present", "active", "indicative", "third", "singular", 5),
        Row("V-IAI-3P", "ἔλυον", "imperfect", "active", "indicative", "third", "plural"),
        Row("V-AAI-3S", "ἔλυσεν", "aorist", "active", "indicative", "third", "singular", 2),
        Row("V-PPI-3S", "λύεται", "present", "middleOrPassive", "indicative", "third", "singular"),
        Row("V-AAS-3S", "λύσῃ", "aorist", "active", "subjunctive", "third", "singular"),
    ];

    [Fact]
    public void Build_FiniteIndicativeActive_HasOnlyTensesFound()
    {
        var sections = ParadigmLayoutBuilder.Build(Lyo);

        var section = sections.ShouldHaveSingleItem();
        section.Id.ShouldBe("finite");
        var table = section.Tables.Single(t => t.Id == "finite.indicative.active");
        table.TitleKeys.ShouldBe(["mood.indicative", "voice.active"]);
        table.Columns.Select(c => c.Key).ShouldBe(["present", "imperfect", "aorist"]);
    }

    [Fact]
    public void Build_ListsAllSixRows_EmptyWhereNoForm()
    {
        var table = ParadigmLayoutBuilder.Build(Lyo).Single().Tables.Single(t => t.Id == "finite.indicative.active");

        table.Rows.Select(r => r.RowKey).ShouldBe(["first.singular", "second.singular", "third.singular", "first.plural", "second.plural", "third.plural"]);
        var firstPlural = table.Rows[3];
        firstPlural.Cells.Count.ShouldBe(3);
        firstPlural.Cells.ShouldAllBe(c => c.Forms.Count == 0);
    }

    [Fact]
    public void Build_PlacesFormsInTheirCells()
    {
        var table = ParadigmLayoutBuilder.Build(Lyo).Single().Tables.Single(t => t.Id == "finite.indicative.active");

        table.Rows[2].Cells.Single(c => c.ColumnKey == "aorist").Forms.Single().Form.ShouldBe("ἔλυσεν");
        table.Rows[2].Cells.Single(c => c.ColumnKey == "present").Forms.Single().Form.ShouldBe("λύει");
        table.Rows[5].Cells.Single(c => c.ColumnKey == "imperfect").Forms.Single().Form.ShouldBe("ἔλυον");
    }

    [Fact]
    public void Build_SplitsMoodsAndVoices_InFixedOrder_AndSkipsEmptyOnes()
    {
        var ids = ParadigmLayoutBuilder.Build(Lyo).Single().Tables.Select(t => t.Id);

        ids.ShouldBe(["finite.indicative.active", "finite.indicative.middleOrPassive", "finite.subjunctive.active"]);
    }

    [Fact]
    public void Build_TwoCodesInOneCell_BothListedMostFrequentFirst()
    {
        LemmaFormInfo[] rows =
        [
            Row("V-AAI-3S", "ἔλυσεν", "aorist", "active", "indicative", "third", "singular", 2),
            Row("V-2AAI-3S", "ἔλυεν", "aorist", "active", "indicative", "third", "singular", 7),
        ];

        var cell = ParadigmLayoutBuilder.Build(rows).Single().Tables.Single().Rows[2].Cells.Single();

        cell.Forms.Select(f => f.Code).ShouldBe(["V-2AAI-3S", "V-AAI-3S"]);
    }

    [Fact]
    public void Build_NoFiniteRows_ReturnsNoSections() =>
        ParadigmLayoutBuilder.Build([]).ShouldBeEmpty();
}
