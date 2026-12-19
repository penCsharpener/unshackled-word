using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.FormFill;
using UnshackledWord.Application.Features.GrammarForms.Layout;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

/// <summary>Roadmap 0037.11 (pure): slot codes, table filter, slot derivation, package and validator of the form-fill mode.</summary>
public class FormFillTests
{
    private static readonly LemmaGroupInfo Luo = new(1, "grc", "G3089 λύω", "G3089", "λύω", "λυω", "lyo", "to loose", "lösen", "verb", ["G3089"], 40, 0, 0, 0);

    private static LemmaFormInfo Form(string code, string form, int occurrences = 3)
    {
        var k = UnshackledWord.Domain.Models.Grammar.GreekMorphologyDecoder.Decode(code);

        return new LemmaFormInfo(ParadigmGroup.Of(k)!, code, "G3089", "nt", "confirmed", k.Tense, k.Voice, k.Mood, k.Person, k.Number, k.Gender, k.Case,
            k.Degree, null, null, null, null, form, FormKeyNormalizer.Key(form, "grc"), [form], occurrences);
    }

    [Theory]
    [InlineData("finite.indicative.active", "first.plural", "present", "V-PAI-1P")]
    [InlineData("finite.subjunctive.passive", "third.singular", "aorist", "V-APS-3S")]
    [InlineData("imperative.active", "second.singular", "present", "V-PAM-2S")]
    [InlineData("infinitive", "active", "aorist", "V-AAN")]
    [InlineData("participle.present.active", "nominative", "singular.masculine", "V-PAP-NSM")]
    public void CellCode_Greek(string table, string row, string column, string expected) =>
        FormFillSlotCode.CellCode(table, row, column, false).ShouldBe(expected);

    [Theory]
    [InlineData("imperative.active", "first.singular", "present")]
    [InlineData("finite.indicative.middlePassive", "first.plural", "present")]
    [InlineData("finite.indicative.active", "first.plural", "futurePerfect")]
    [InlineData("nominal.nominative", "nominative", "singular")]
    public void CellCode_NotOneVerbForm_IsNull(string table, string row, string column) =>
        FormFillSlotCode.CellCode(table, row, column, false).ShouldBeNull();

    [Theory]
    [InlineData("finite.qal", "3ms", "perfect", "Vqp3ms")]
    [InlineData("infinitive.qal", "infinitiveConstruct", "x", "Vqcc")]
    [InlineData("participle.qal", "participleActive", "ms", "Vqrmsa")]
    public void CellCode_Hebrew(string table, string row, string column, string expected) =>
        FormFillSlotCode.CellCode(table, row, column, true).ShouldBe(expected);

    [Theory]
    [InlineData("finite.indicative.*", "finite.indicative.active", true)]
    [InlineData("finite.indicative.*", "finite.indicative", true)]
    [InlineData("finite.indicative.*", "finite.subjunctive.active", false)]
    [InlineData("participle.*", "participle.present.active", true)]
    [InlineData("participle.*", "participleX.a", false)]
    [InlineData("infinitive", "infinitive", true)]
    [InlineData("finite.indicative.active", "finite.indicative.passive", false)]
    public void TableFilter_Matches(string pattern, string table, bool expected)
    {
        FormFillTableFilter.TryParse(pattern, out var filter, out _).ShouldBeTrue();
        filter!.Matches(table).ShouldBe(expected);
    }

    [Fact]
    public void TableFilter_EmptyIsEveryTable_AndGarbageIsRefused()
    {
        FormFillTableFilter.TryParse(" ", out var none, out var error).ShouldBeTrue();
        none.ShouldBeNull();
        error.ShouldBeNull();
        FormFillTableFilter.TryParse("finite..*", out _, out _).ShouldBeFalse();
        FormFillTableFilter.TryParse("fin ite", out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void AdditionTableContext_MapsEmptySlotToItsTable_WithAttestedNeighbours()
    {
        var forms = new[] { Form("V-PAI-1S", "λύω"), Form("V-PAI-2S", "λύεις"), Form("V-PAI-3S", "λύει", 9) };
        var context = AdditionTableContext.Build(ParadigmLayoutBuilder.Build(forms, "verb"), "grc", "verb");

        var (table, neighbours) = context["V-PAI-1P"];
        table.ShouldBe("finite.indicative.active");
        neighbours.Select(n => n.Form).ShouldBe(["λύω", "λύεις", "λύει"], ignoreOrder: true);
        neighbours.ShouldAllBe(n => n.Label.Length > 0);
        context.ContainsKey("V-PAI-1S").ShouldBeTrue();
        context.ContainsKey("N-NSM").ShouldBeFalse();
    }

    private static List<FormFillSlot> Slots(IReadOnlyList<LemmaFormInfo> forms, string? filter, params GrammarFormAddition[] additions)
    {
        FormFillTableFilter.TryParse(filter, out var parsed, out _);

        return FormFillSlots.Derive(ParadigmLayoutBuilder.Build(forms, "verb"), "grc", "verb", parsed, additions, false);
    }

    private static GrammarFormAddition Addition(string code, string form, string status) =>
        new(1, "G3089 λύω", "G3089", code, "", form, FormKeyNormalizer.Key(form, "grc"), "x", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, status);

    [Fact]
    public void Derive_ListsEmptyCellsOfTheFilteredTables_WithGermanLabel()
    {
        // present and aorist columns, only 1sg and 3sg attested in the present
        var forms = new[] { Form("V-PAI-1S", "λύω"), Form("V-PAI-3S", "λύει"), Form("V-AAI-3S", "ἔλυσεν") };

        var slots = Slots(forms, "finite.indicative.*");

        slots.Select(s => s.Code).ShouldContain("V-PAI-1P");
        slots.Select(s => s.Code).ShouldContain("V-AAI-1S");
        slots.Select(s => s.Code).ShouldNotContain("V-PAI-1S");
        slots.Select(s => s.Code).ShouldNotContain("V-AAI-3S");
        slots.Single(s => s.Code == "V-PAI-1P").Label.ShouldBe("Verb Präsens Aktiv Indikativ 1. Person Plural");
        slots.ShouldAllBe(s => s.TableId.StartsWith("finite.indicative"));
        slots.Select(s => s.Code).Distinct().Count().ShouldBe(slots.Count);
    }

    [Fact]
    public void Derive_SkipsSlotsWithAnyAddition_AndRejectedOnesUnlessAsked()
    {
        var forms = new[] { Form("V-PAI-1S", "λύω") };
        var additions = new[] { Addition("V-PAI-1P", "λύομεν", "proposed"), Addition("V-PAI-2P", "λύετε", "confirmed"), Addition("V-PAI-3P", "λύουσιν", "rejected") };
        FormFillTableFilter.TryParse("finite.indicative.active", out var filter, out _);
        var sections = ParadigmLayoutBuilder.Build(forms, "verb");

        var plain = FormFillSlots.Derive(sections, "grc", "verb", filter, additions, includeRejected: false).Select(s => s.Code).ToList();
        var withRejected = FormFillSlots.Derive(sections, "grc", "verb", filter, additions, includeRejected: true).Select(s => s.Code).ToList();

        plain.ShouldNotContain("V-PAI-1P");
        plain.ShouldNotContain("V-PAI-2P");
        plain.ShouldNotContain("V-PAI-3P");
        withRejected.ShouldContain("V-PAI-3P");
        withRejected.ShouldNotContain("V-PAI-1P");
    }

    [Fact]
    public void Derive_SkipsSlotsAnsweredNone_UnlessReAsked()
    {
        var forms = new[] { Form("V-PAI-1S", "λύω") };
        var answeredNone = new HashSet<string>(StringComparer.Ordinal) { "V-PAI-2S", "V-PAI-3P" };
        FormFillTableFilter.TryParse("finite.indicative.active", out var filter, out _);
        var sections = ParadigmLayoutBuilder.Build(forms, "verb");

        var plain = FormFillSlots.Derive(sections, "grc", "verb", filter, [], includeRejected: false, answeredNone).Select(s => s.Code).ToList();
        var reAsked = FormFillSlots.Derive(sections, "grc", "verb", filter, [], includeRejected: true, answeredNone).Select(s => s.Code).ToList();

        plain.ShouldNotContain("V-PAI-2S");
        plain.ShouldNotContain("V-PAI-3P");
        plain.ShouldContain("V-PAI-3S");
        reAsked.ShouldContain("V-PAI-2S");
        reAsked.ShouldContain("V-PAI-3P");
        reAsked.Count.ShouldBe(plain.Count + 2);
    }

    private static FormFillGroupPlan Plan(params string[] slotCodes)
    {
        var slots = slotCodes.Select(c => new FormFillSlot(c, FormFillSlots.Label(c, "grc", "verb"), "finite.indicative.active", "x", "y")).ToList();

        return new FormFillGroupPlan(Luo, [new FormFillKnownForm("V-PAI-1S", "Verb Präsens Aktiv Indikativ 1. Person Singular", "λύω")], [], slots,
            new HashSet<(string, string)> { ("V-PAI-3S", FormKeyNormalizer.Key("λύει", "grc")) }, new HashSet<(string, string)> { ("V-PAI-2P", FormKeyNormalizer.Key("λύετε", "grc")) });
    }

    [Fact]
    public void Package_HasContextAndSlots_AndTheProblemOnlyOnTheSecondCall()
    {
        var plan = Plan("V-PAI-1P");
        var first = FormFillPackage.Build(plan, plan.Slots.Select(s => (s, (string?)null)));
        var second = FormFillPackage.Build(plan, plan.Slots.Select(s => (s, (string?)"zu kurz")));

        first.ShouldContain("\"lemma\":\"λύω\"");
        first.ShouldContain("\"meaning\":\"lösen\"");
        first.ShouldContain("\"form\":\"λύω\"");
        first.ShouldContain("\"code\":\"V-PAI-1P\"");
        first.ShouldNotContain("problem");
        first.ShouldNotContain("additions");
        second.ShouldContain("\"problem\":\"zu kurz\"");
    }

    [Fact]
    public void Parse_ReadsNullForms()
    {
        var answers = FormFillPackage.Parse("""{"slots":[{"code":" V-PAI-1P ","form":"λύομεν"},{"code":"V-PAI-2P","form":null},{"form":"x"}]}""");

        answers.ShouldBe([new FormFillAnswer("V-PAI-1P", "λύομεν"), new FormFillAnswer("V-PAI-2P", null)]);
        Should.Throw<System.Text.Json.JsonException>(() => FormFillPackage.Parse("{}"));
    }

    [Fact]
    public void Validator_AcceptsAFittingForm_AndReportsNullAsNotStored()
    {
        var plan = Plan("V-PAI-1P", "V-PAI-2S");
        var check = FormFillValidator.Check(plan, plan.Slots, [new FormFillAnswer("V-PAI-1P", "λύομεν"), new FormFillAnswer("V-PAI-2S", null)]);

        var ok = check.Verdicts.Single(v => v.Slot.Code == "V-PAI-1P");
        ok.Outcome.ShouldBe(FormFillOutcome.Accepted);
        ok.Candidate!.Code.ShouldBe("V-PAI-1P");
        check.Verdicts.Single(v => v.Slot.Code == "V-PAI-2S").Outcome.ShouldBe(FormFillOutcome.Null);
        check.Extras.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("lyomen", "griechische")]
    [InlineData("λύομεν λύετε", "griechische")]
    [InlineData("  ", FormFillValidator.Empty)]
    public void Validator_RejectsWrongLetters(string form, string reasonPart)
    {
        var plan = Plan("V-PAI-1P");
        var verdict = FormFillValidator.Check(plan, plan.Slots, [new FormFillAnswer("V-PAI-1P", form)]).Verdicts.Single();

        verdict.Outcome.ShouldBe(FormFillOutcome.Rejected);
        verdict.Reason!.ShouldContain(reasonPart);
    }

    [Fact]
    public void Validator_RejectsAttestedDuplicateMissingTwiceAndWrongPartOfSpeech_AndListsExtras()
    {
        var plan = Plan("V-PAI-3S", "V-PAI-2P", "V-PAI-1P", "V-AAI-3S", "V-PAI-3P");
        var check = FormFillValidator.Check(plan, plan.Slots,
        [
            new FormFillAnswer("V-PAI-3S", "λύει"),
            new FormFillAnswer("V-PAI-2P", "λύετε"),
            new FormFillAnswer("V-AAI-3S", "ἔλυσεν"),
            new FormFillAnswer("V-AAI-3S", "ἔλυσε"),
            new FormFillAnswer("V-PAI-1S", "λύω"),
        ]);

        string Reason(string code) => check.Verdicts.Single(v => v.Slot.Code == code).Reason!;
        Reason("V-PAI-3S").ShouldBe(FormFillValidator.Attested);
        Reason("V-PAI-2P").ShouldBe(FormFillValidator.Duplicate);
        Reason("V-PAI-1P").ShouldBe(FormFillValidator.Missing);
        Reason("V-AAI-3S").ShouldBe(FormFillValidator.Twice);
        Reason("V-PAI-3P").ShouldBe(FormFillValidator.Missing);
        check.Extras.Select(e => e.Code).ShouldBe(["V-PAI-1S"]);
    }

    [Fact]
    public void Validator_RejectsACodeThatDoesNotFitThePartOfSpeech()
    {
        var plan = new FormFillGroupPlan(Luo, [], [], [new FormFillSlot("N-NSM", "x", "t", "r", "c")], new HashSet<(string, string)>(), new HashSet<(string, string)>());
        var verdict = FormFillValidator.Check(plan, plan.Slots, [new FormFillAnswer("N-NSM", "λόγος")]).Verdicts.Single();

        verdict.Outcome.ShouldBe(FormFillOutcome.Rejected);
    }
}
