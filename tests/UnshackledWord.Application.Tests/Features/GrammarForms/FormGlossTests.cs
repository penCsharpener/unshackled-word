using System.Text.Json;
using UnshackledWord.Application.Features.GrammarForms.Glosses;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

/// <summary>Roadmap 0037.7: validator, package builder, selection encoding and labels of the AI mode <c>form-gloss</c>.</summary>
public class FormGlossTests
{
    private static readonly FormGlossCode Aai3s = new("V-AAI-3S", "", "Verb Aorist Aktiv Indikativ 3. Person Singular", "ἔλυσεν");
    private static readonly FormGlossCode Pai1p = new("V-PAI-1P", "", "Verb Präsens Aktiv Indikativ 1. Person Plural", "λύομεν");
    private static readonly FormGlossCode Qal3msSuffix = new("Vqp3ms", "3ms", "Verb Qal Perfekt (Qatal) 3. Person Singular maskulin, Suffix 3ms", "קְטָלוֹ");

    private static FormGlossCandidateRow Row(string code, string form, string lemmaKey = "G3089 λύω", string? suffix = null) => new()
    {
        LemmaKey = lemmaKey,
        Lemma = lemmaKey.Split(' ')[1],
        Language = "grc",
        PartOfSpeech = "verb",
        BaseStrongs = lemmaKey.Split(' ')[0],
        Code = code,
        Suffix = suffix ?? string.Empty,
        Form = form,
        Meanings = "lösen\u001Fauflösen\u001Flösen",
        GermanDefinition = "lösen, losbinden",
    };

    // ---- validator ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Validator_AcceptsOneGlossPerCode_AndCleansIt()
    {
        var check = FormGlossValidator.Check([Aai3s, Pai1p], [new("V-AAI-3S", "", "  er/sie/es   löste "), new("V-PAI-1P", "", "wir lösen")]);

        check.Verdicts.ShouldAllBe(v => v.Ok);
        check.Verdicts[0].Gloss.ShouldBe("er/sie/es löste");
        check.Extras.ShouldBeEmpty();
    }

    [Fact]
    public void Validator_RejectsAMissingCode()
    {
        var check = FormGlossValidator.Check([Aai3s, Pai1p], [new("V-AAI-3S", "", "er/sie/es löste")]);

        check.Verdicts.Single(v => v.Code == Pai1p).Reason.ShouldBe(FormGlossValidator.Missing);
        check.Verdicts.Single(v => v.Code == Aai3s).Ok.ShouldBeTrue();
    }

    [Fact]
    public void Validator_ListsAnExtraCode_WithoutStoringIt()
    {
        var check = FormGlossValidator.Check([Aai3s], [new("V-AAI-3S", "", "er/sie/es löste"), new("V-FAI-3S", "", "er/sie/es wird lösen")]);

        check.Verdicts.Single().Ok.ShouldBeTrue();
        check.Extras.Single().Code.ShouldBe("V-FAI-3S");
        check.Extras.Single().Reason.ShouldBe(FormGlossValidator.Extra);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validator_RejectsAnEmptyGloss(string gloss)
    {
        FormGlossValidator.Check([Aai3s], [new("V-AAI-3S", "", gloss)]).Verdicts.Single().Reason.ShouldBe(FormGlossValidator.Empty);
    }

    [Fact]
    public void Validator_RejectsTwoDifferentGlossesForOneCode()
    {
        var check = FormGlossValidator.Check([Aai3s], [new("V-AAI-3S", "", "er/sie/es löste"), new("V-AAI-3S", "", "er/sie/es hat gelöst")]);

        check.Verdicts.Single().Reason.ShouldBe(FormGlossValidator.Twice);
    }

    [Theory]
    [InlineData("er löste ἔλυσεν", "Greek or Hebrew")]
    [InlineData("er löste; er band los", "Alternatives")]
    [InlineData("**er löste**", "markup")]
    [InlineData("\"er löste\"", "Quotation")]
    [InlineData("er löste\nsie löste", "line")]
    public void Validator_RejectsBrokenGlosses(string gloss, string reason)
    {
        FormGlossValidator.Check([Aai3s], [new("V-AAI-3S", "", gloss)]).Verdicts.Single().Reason!.ShouldContain(reason);
    }

    [Fact]
    public void Validator_MatchesHebrewCodesBySuffix()
    {
        var wrongSuffix = FormGlossValidator.Check([Qal3msSuffix], [new("Vqp3ms", "", "er tötete ihn")]);
        wrongSuffix.Verdicts.Single().Reason.ShouldBe(FormGlossValidator.Missing);
        wrongSuffix.Extras.Single().Code.ShouldBe("Vqp3ms");

        FormGlossValidator.Check([Qal3msSuffix], [new("Vqp3ms", "3ms", "er tötete ihn")]).Verdicts.Single().Ok.ShouldBeTrue();
    }

    // ---- package ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Plans_GroupRowsPerLemma_TakeTheFirstSpellingPerCode_AndDecodeTheLabel()
    {
        var plans = FormGlossPackage.Plans([Row("V-AAI-3S", "ἔλυσεν"), Row("V-AAI-3S", "ἔλυσε"), Row("V-PAI-1P", "λύομεν"), Row("V-PAI-3S", "ἀγαπᾷ", "G0025 ἀγαπάω")]);

        plans.Count.ShouldBe(2);
        var luo = plans[0];
        luo.LemmaKey.ShouldBe("G3089 λύω");
        luo.Codes.Select(c => c.Code).ShouldBe(["V-AAI-3S", "V-PAI-1P"]);
        luo.Codes[0].Example.ShouldBe("ἔλυσεν");
        luo.Codes[0].Label.ShouldBe("Verb Aorist Aktiv Indikativ 3. Person Singular");
        luo.Meanings.ShouldBe(["lösen", "auflösen"]);
        luo.GermanDefinition.ShouldBe("lösen, losbinden");
    }

    [Fact]
    public void Build_WritesTheGroupContextAndEveryForm_SuffixAndProblemOnlyWhenSet()
    {
        var plan = new FormGlossGroupPlan("G3089 λύω", "λύω", "grc", "verb", ["lösen"], null, [Aai3s, Qal3msSuffix]);

        var json = FormGlossPackage.Build(plan, [(Aai3s, null), (Qal3msSuffix, FormGlossValidator.Empty)]);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        root.GetProperty("lemmaKey").GetString().ShouldBe("G3089 λύω");
        root.TryGetProperty("germanDefinition", out _).ShouldBeFalse();
        var forms = root.GetProperty("forms");
        forms.GetArrayLength().ShouldBe(2);
        forms[0].GetProperty("label").GetString().ShouldBe(Aai3s.Label);
        forms[0].GetProperty("example").GetString().ShouldBe("ἔλυσεν");
        forms[0].TryGetProperty("suffix", out _).ShouldBeFalse();
        forms[0].TryGetProperty("problem", out _).ShouldBeFalse();
        forms[1].GetProperty("suffix").GetString().ShouldBe("3ms");
        forms[1].GetProperty("problem").GetString().ShouldBe(FormGlossValidator.Empty);
        json.ShouldContain("λύω");
    }

    [Fact]
    public void Parse_ReadsCodeSuffixAndGloss_AndThrowsForABrokenAnswer()
    {
        var answers = FormGlossPackage.Parse("""{"glosses":[{"code":"V-AAI-3S","gloss":"er/sie/es löste"},{"code":"Vqp3ms","suffix":"3ms","gloss":"er tötete ihn"},{"code":1}]}""");

        answers.Count.ShouldBe(2);
        answers[0].ShouldBe(new FormGlossAnswer("V-AAI-3S", "", "er/sie/es löste"));
        answers[1].Suffix.ShouldBe("3ms");
        Should.Throw<JsonException>(() => FormGlossPackage.Parse("""{"texts":[]}"""));
    }

    // ---- selection and labels -------------------------------------------------------------------------------------------------------

    [Fact]
    public void Selection_RoundTripsThroughTheRunColumn_AndRejectsUnknownValues()
    {
        var verbs = FormGlossSelection.TryCreate("grc", "verb", out _)!;
        FormGlossSelection.Decode(verbs.Encode()).ShouldBe(verbs);
        FormGlossSelection.Decode(FormGlossSelection.TryCreate("hbo", null, out _)!.Encode()).ShouldBe(new FormGlossSelection("hbo", null));

        FormGlossSelection.TryCreate("lat", "verb", out var languageError).ShouldBeNull();
        languageError.ShouldNotBeNull();
        FormGlossSelection.TryCreate("grc", "gerund", out var posError).ShouldBeNull();
        posError.ShouldNotBeNull();
        FormGlossSelection.Decode(0).ShouldBeNull();
    }

    [Fact]
    public void Selection_StoredValuesStayStable_SoResumedRunsSelectTheSameGroups()
    {
        // Stored in AgentRuns.BibleBookId: the lists may only grow at the end
        new FormGlossSelection("grc", null).Encode().ShouldBe(100);
        new FormGlossSelection("grc", "verb").Encode().ShouldBe(101);
        new FormGlossSelection("hbo", "noun").Encode().ShouldBe(202);
        new FormGlossSelection("arc", "article").Encode().ShouldBe(311);
        FormGlossSelection.Decode(312).ShouldBeNull();
        FormGlossSelection.Decode(400).ShouldBeNull();
    }

    [Fact]
    public void Label_OfAHebrewRow_UsesTheGrammarSearchLabels_AndNamesTheSuffix()
    {
        var row = new FormGlossCandidateRow
        {
            Language = "hbo", PartOfSpeech = "verb", Code = "Vqp3ms", Suffix = "3ms", Stem = "qal", HebrewForm = "perfect", Person = "third", Number = "singular", Gender = "masculine",
        };

        var label = FormGlossLabel.For(row);

        label.ShouldStartWith("Verb Qal Perfekt (Qatal) 3. Person");
        label.ShouldEndWith(", Suffix 3ms");
    }
}
