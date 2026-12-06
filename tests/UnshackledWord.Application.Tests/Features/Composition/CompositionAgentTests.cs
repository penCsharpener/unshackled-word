using System.Text.Json;
using UnshackledWord.Application.Features.AgentMapping;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Tests.Features.AgentMapping;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Tests.Features.Composition;

/// <summary>Roadmap 0034.8: package, answer validator, prompt files and batch order of the agent mode <c>composition</c>.</summary>
public class CompositionAgentTests
{
    private const int Hebrew = CompositionLanguage.Hebrew;
    private const int Aramaic = CompositionLanguage.Aramaic;
    private const int Greek = CompositionLanguage.Greek;

    private static readonly CompositionValidationContext Context = new(
        [
            new("G0094", Greek), new("G1342", Greek), new("G1349", Greek), new("G3140", Greek), new("G4901", Greek), new("G4862", Greek),
            new("G1909", Greek), new("G3624G", Greek), new("G3624H", Greek), new("G2095", Greek), new("G0093", Greek), new("G5000", Greek),
            new("H3789", Hebrew), new("H4385", Hebrew), new("H1111", Hebrew), new("H7777", Aramaic), new("H7778", Aramaic), new("H2222", Hebrew),
        ],
        new Dictionary<string, IReadOnlyList<string>> { ["G5000"] = ["G0094"] });

    private static CompositionCandidate Cand(string key, string word, string? gloss = null, string? why = null) => new(key, word, gloss, null, why);

    private static CompositionInput Ari(params string[] keys) =>
        new("G0094", Greek, "ἄδικος", Candidates: keys.Select(k => Cand(k, k)).ToList());

    private static CompositionAnswerRow Answer(string key, string outcome = "links", string confidence = "high", string? note = "evidence", params CompositionAnswerPart[] parts) =>
        new(key, outcome, confidence, parts, note);

    private static CompositionAnswerPart Part(string kind, string? key = null, string? form = null, int? position = null, bool hedged = false) => new(kind, key, form, position, hedged);

    private static CompositionVerdict Check(CompositionInput entry, CompositionAnswerRow answer) => CompositionAnswerValidator.Check(entry, answer, Context);

    private static string Rejected(CompositionInput entry, CompositionAnswerRow answer)
    {
        var verdict = Check(entry, answer);
        verdict.Kind.ShouldBe(CompositionVerdictKind.Rejected, verdict.Reason);

        return verdict.Reason!;
    }

    // ---- validator: accept ----

    [Fact]
    public void Accepts_TheG0094Example_PrivativePrefixAndStem()
    {
        var verdict = Check(Ari("G1342"), Answer("G0094", parts: [Part("prefix", form: "ἀ-"), Part("stem", "G1342")]));

        verdict.Kind.ShouldBe(CompositionVerdictKind.Accept, verdict.Reason);
        verdict.Plan!.Outcome.ShouldBe("links");
        verdict.Plan.Parts.Select(p => (p.Position, p.ComponentKey, p.ComponentForm, p.Kind)).ShouldBe(
            [(1, null, "ἀ-", "prefix"), (2, "G1342", null, "stem")]);
    }

    [Fact]
    public void Accepts_TwoPrefixKeysAndAStem()
    {
        var entry = new CompositionInput("G4901", Greek, "συνεπιμαρτυρέω", Candidates: [Cand("G4862", "σύν"), Cand("G1909", "ἐπί"), Cand("G3140", "μαρτυρέω")]);
        var verdict = Check(entry,
            Answer("G4901", parts: [Part("prefix", "G4862", position: 1), Part("prefix", "G1909", position: 2), Part("stem", "G3140", position: 3)]));

        verdict.Kind.ShouldBe(CompositionVerdictKind.Accept, verdict.Reason);
    }

    [Fact]
    public void Accepts_AnAramaicWordWithAHebrewRoot()
    {
        var entry = new CompositionInput("H7777", Aramaic, "x", Candidates: [Cand("H3789", "כתב")]);

        Check(entry, Answer("H7777", parts: [Part("root", "H3789")])).Kind.ShouldBe(CompositionVerdictKind.Accept);
    }

    [Fact]
    public void Accepts_AHebrewRootFormWithoutAnEntry_AndKeepsOnlyTheConsonants()
    {
        var entry = new CompositionInput("H4385", Hebrew, "x");
        var verdict = Check(entry, Answer("H4385", parts: [Part("root", form: "כָּתַב", hedged: true)]));

        verdict.Kind.ShouldBe(CompositionVerdictKind.Accept, verdict.Reason);
        verdict.Plan!.Parts[0].ComponentForm.ShouldBe("כתב");
        verdict.Plan.Parts[0].Hedged.ShouldBeTrue();
    }

    [Fact]
    public void Accepts_BorrowedFromAcrossLanguages_AndPrimitiveForeignUnknownWithoutParts()
    {
        var entry = new CompositionInput("G0094", Greek, "x", Candidates: [Cand("H3789", "כתב")]);

        Check(entry, Answer("G0094", parts: [Part("borrowedFrom", "H3789")])).Kind.ShouldBe(CompositionVerdictKind.Accept);

        foreach (var outcome in new[] { "primitive", "foreign", "unknown" })
        {
            var verdict = Check(entry, Answer("G0094", outcome, note: null));
            verdict.Kind.ShouldBe(CompositionVerdictKind.Accept, outcome);
            verdict.Plan!.Parts.ShouldBeEmpty();
        }
    }

    [Fact]
    public void Accepts_AnAmbiguityCandidate_ThePlanNamesTheChosenRow()
    {
        var entry = new CompositionInput("G0093", Greek, "x", Parse: new CompositionParseInfo("ambiguous", Ambiguities:
            [new("G3624", [new("G3624G", "οἶκος", "house", "G"), new("G3624H", "οἶκος", "household", "H")])]));

        var verdict = Check(entry, Answer("G0093", parts: [Part("derivedFrom", "G3624H")]));

        verdict.Kind.ShouldBe(CompositionVerdictKind.Accept, verdict.Reason);
        verdict.Plan!.Parts[0].ComponentKey.ShouldBe("G3624H");
    }

    [Fact]
    public void Accepts_EuPrefixKey() =>
        Check(new CompositionInput("G0094", Greek, "x", Candidates: [Cand("G2095", "εὖ"), Cand("G1342", "δίκαιος")]),
                Answer("G0094", parts: [Part("prefix", "G2095"), Part("stem", "G1342")]))
            .Kind.ShouldBe(CompositionVerdictKind.Accept);

    // ---- validator: reject, one per rule ----

    [Fact]
    public void Rejects_AnInventedKey() =>
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("stem", "G9999")])).ShouldContain("G9999");

    [Fact]
    public void Rejects_AMalformedKey()
    {
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("stem", "g1342")])).ShouldContain("not a Strong's key");
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("stem", "G26")])).ShouldContain("not a Strong's key");
    }

    [Fact]
    public void Rejects_ASelfLink() =>
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("derivedFrom", "G0094")])).ShouldContain("itself");

    [Fact]
    public void Rejects_EmptyLinks() =>
        Rejected(Ari("G1342"), Answer("G0094")).ShouldContain("at least one part");

    [Theory]
    [InlineData("primitive")]
    [InlineData("foreign")]
    [InlineData("unknown")]
    public void Rejects_PartsWithAnOutcomeThatHasNone(string outcome) =>
        Rejected(Ari("G1342"), Answer("G0094", outcome, parts: [Part("stem", "G1342")])).ShouldContain("no parts");

    [Fact]
    public void Rejects_AnUnknownOutcome_AndAKeyThatIsNotTheEntry()
    {
        Rejected(Ari("G1342"), Answer("G0094", "maybe")).ShouldContain("outcome");
        Rejected(Ari("G1342"), Answer("G4901", parts: [Part("stem", "G1342")])).ShouldContain("not the entry");
    }

    [Fact]
    public void Rejects_AFormOutsideTheClosedPrefixTable() =>
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("prefix", form: "σύν-"), Part("stem", "G1342")])).ShouldContain("closed table");

    [Fact]
    public void Rejects_APrefixKeyOutsideThePrepositionTable() =>
        Rejected(Ari("G1342", "G3140"), Answer("G0094", parts: [Part("prefix", "G3140"), Part("stem", "G1342")])).ShouldContain("preposition table");

    [Fact]
    public void Rejects_AStemThatIsNotLast_AndTwoStems()
    {
        Rejected(Ari("G1342", "G3140"), Answer("G0094", parts: [Part("stem", "G1342"), Part("compoundPart", "G3140")])).ShouldContain("last");
        Rejected(Ari("G1342", "G3140"), Answer("G0094", parts: [Part("stem", "G1342"), Part("stem", "G3140")])).ShouldContain("more than one stem");
    }

    [Fact]
    public void Rejects_AGreekRoot_AndAHebrewStem()
    {
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("root", "G1342")])).ShouldContain("Hebrew and Aramaic");
        Rejected(new CompositionInput("H4385", Hebrew, "x", Candidates: [Cand("H3789", "x")]), Answer("H4385", parts: [Part("stem", "H3789")])).ShouldContain("Greek words only");
    }

    [Fact]
    public void Rejects_AnUnknownKind() =>
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("origin", "G1342")])).ShouldContain("kind");

    [Fact]
    public void Rejects_ALanguageMismatch()
    {
        // a Greek word is not derived from a Hebrew one, a Hebrew word has no Aramaic root, an Aramaic word is not derived from a Hebrew one
        Rejected(new CompositionInput("G0094", Greek, "x", Candidates: [Cand("H3789", "x")]), Answer("G0094", parts: [Part("derivedFrom", "H3789")])).ShouldContain("cannot be");
        Rejected(new CompositionInput("H4385", Hebrew, "x", Candidates: [Cand("H7777", "x")]), Answer("H4385", parts: [Part("root", "H7777")])).ShouldContain("cannot be");
        Rejected(new CompositionInput("H7778", Aramaic, "x", Candidates: [Cand("H3789", "x")]), Answer("H7778", parts: [Part("derivedFrom", "H3789")])).ShouldContain("cannot be");
    }

    [Theory]
    [InlineData("א")]
    [InlineData("אבגדה")]
    [InlineData("abc")]
    [InlineData("כת ב")]
    public void Rejects_HebrewRootLettersOutsideTwoToFourConsonants(string letters) =>
        Rejected(new CompositionInput("H4385", Hebrew, "x"), Answer("H4385", parts: [Part("root", form: letters)])).ShouldContain("consonants");

    [Fact]
    public void Rejects_AKeyAndAFormInOnePart_AndAPartWithNeither()
    {
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("stem", "G1342", "ἀ-")])).ShouldContain("only one");
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("stem")])).ShouldContain("neither");
    }

    [Fact]
    public void Rejects_FormOnlyPartsOfOtherKinds() =>
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("derivedFrom", form: "δικ")])).ShouldContain("needs a key");

    [Fact]
    public void Rejects_AWrongPosition() =>
        Rejected(Ari("G1342"), Answer("G0094", parts: [Part("prefix", form: "ἀ-", position: 1), Part("stem", "G1342", position: 3)])).ShouldContain("Positions");

    [Fact]
    public void Rejects_LinksWithoutEvidence_AndAnOverlongNote()
    {
        Rejected(Ari("G1342"), Answer("G0094", note: null, parts: [Part("stem", "G1342")])).ShouldContain("evidence");
        Rejected(Ari("G1342"), Answer("G0094", note: new string('x', CompositionAnswerValidator.MaxNoteLength + 1), parts: [Part("stem", "G1342")])).ShouldContain("note");
    }

    [Fact]
    public void Rejects_ACycleWithAConfirmedSet() =>
        // G5000 is confirmed as formed from G0094: G0094 cannot be formed from G5000
        Rejected(Ari("G5000"), Answer("G0094", parts: [Part("derivedFrom", "G5000")])).ShouldContain("cycle");

    // ---- validator: flagged and dropped ----

    [Fact]
    public void Flags_LowConfidence_AKeyOutsideTheCandidates()
    {
        Check(Ari("G1342"), Answer("G0094", confidence: "low", parts: [Part("stem", "G1342")])).Kind.ShouldBe(CompositionVerdictKind.Flagged);

        var outside = Check(Ari("G1342"), Answer("G0094", parts: [Part("stem", "G1349")]));
        outside.Kind.ShouldBe(CompositionVerdictKind.Flagged);
        outside.Reason.ShouldContain("G1349");
    }

    [Fact]
    public void Flags_AnAnswerThatContradictsAConfirmedTextParseSet()
    {
        var existing = new CompositionExistingSet("text-parse", "links", [new("G1342", null, "stem")]);
        var verdict = Check(Ari("G1342", "G1349") with { Existing = existing }, Answer("G0094", parts: [Part("stem", "G1349")]));

        verdict.Kind.ShouldBe(CompositionVerdictKind.Flagged);
        verdict.Reason.ShouldContain("text-parse");
        verdict.Plan.ShouldBeNull();
    }

    [Fact]
    public void Flags_AnOutcomeThatContradictsAConfirmedSet() =>
        Check(Ari("G1342") with { Existing = new CompositionExistingSet("vocab", "links", [new("G1342", null, "stem")]) }, Answer("G0094", "primitive", note: null))
            .Kind.ShouldBe(CompositionVerdictKind.Flagged);

    [Fact]
    public void Drops_AnAnswerThatAgreesWithTheConfirmedSet_ARepeatedUnknown_AndAHumanSet()
    {
        var existing = new CompositionExistingSet("text-parse", "links", [new("G1342", null, "stem")]);

        Check(Ari("G1342") with { Existing = existing }, Answer("G0094", parts: [Part("stem", "G1342")])).Kind.ShouldBe(CompositionVerdictKind.Dropped);
        Check(Ari("G1342") with { Existing = existing }, Answer("G0094", "unknown", note: null)).Kind.ShouldBe(CompositionVerdictKind.Dropped);
        Check(Ari("G1342") with { Existing = existing with { Source = "human" } }, Answer("G0094", parts: [Part("stem", "G1349")])).Kind.ShouldBe(CompositionVerdictKind.Dropped);
    }

    // ---- parser ----

    [Fact]
    public void Parser_ReadsRows_AndDropsUnknownAndDuplicateKeys()
    {
        const string json = """
            {"answers":[
              {"key":"G0094","outcome":"links","confidence":"high","parts":[{"kind":"prefix","form":"ἀ-","position":1},{"kind":"stem","key":"G1342","position":2,"hedged":true}],"note":"privative"},
              {"key":"G0094","outcome":"primitive","confidence":"high"},
              {"key":"G7777","outcome":"unknown","confidence":"low"},
              {"outcome":"unknown"}
            ]}
            """;

        var parsed = CompositionAnswerParser.Parse(json, ["G0094", "G0093"]);

        parsed.Rows.Count.ShouldBe(1);
        parsed.Rows[0].Parts.Select(p => (p.Kind, p.Key, p.Form, p.Position, p.Hedged)).ShouldBe([("prefix", null, "ἀ-", 1, false), ("stem", "G1342", null, 2, true)]);
        parsed.Rows[0].Note.ShouldBe("privative");
        parsed.Problems.Count.ShouldBe(3);
        parsed.Problems.ShouldContain(p => p.Contains("G7777"));
    }

    [Fact]
    public void Parser_InvalidJson_Throws() =>
        Should.Throw<JsonException>(() => CompositionAnswerParser.Parse("not json", ["G0094"]));

    // ---- package ----

    private static CompositionInput Full() => new(
        "G0093", Greek, "ἀδικία", "adikia", "injustice", "G:N-F",
        "<b>ἀ-δικία</b>, <i>-ας</i>, ἡ, " + new string('x', 700),
        "from G0094", "unrighteousness",
        new CompositionParseInfo("ambiguous", "from G3624 and G1342", "G3624: G3624G,G3624H",
            [new("G3624", [new("G3624G", "οἶκος", "house", "G"), new("G3624H", "οἶκος", "household", "H")])]),
        [new("G3140", "μαρτυρέω", "to testify", "σύν + μαρτυρέω")],
        [Cand("G0094", "ἄδικος", why: "strongs-number"), Cand("G1342", "δίκαιος", "righteous", "strongs-number"), Cand("G1342", "dup"), Cand("G3624G", "οἶκος")]);

    [Fact]
    public void Package_CarriesEveryEvidenceFieldOfTheEntry()
    {
        using var doc = JsonDocument.Parse(CompositionPackage.Build(Greek, [Full()]));
        var root = doc.RootElement;
        var entry = root.GetProperty("entries")[0];

        root.GetProperty("lang").GetString().ShouldBe("greek");
        entry.GetProperty("key").GetString().ShouldBe("G0093");
        entry.GetProperty("word").GetString().ShouldBe("ἀδικία");
        entry.GetProperty("gloss").GetString().ShouldBe("injustice");
        entry.GetProperty("derivation").GetString().ShouldBe("from G0094");
        entry.GetProperty("def").GetString().ShouldBe("unrighteousness");
        entry.GetProperty("parse").GetProperty("reason").GetString().ShouldBe("ambiguous");
        entry.GetProperty("ambiguous")[0].GetProperty("ref").GetString().ShouldBe("G3624");
        entry.GetProperty("ambiguous")[0].GetProperty("candidates").GetArrayLength().ShouldBe(2);
        entry.GetProperty("ambiguous")[0].GetProperty("candidates")[1].GetProperty("extra").GetString().ShouldBe("H");
        entry.GetProperty("siblings")[0].GetProperty("composition").GetString().ShouldBe("σύν + μαρτυρέω");
        entry.TryGetProperty("existing", out _).ShouldBeFalse();
        entry.TryGetProperty("problem", out _).ShouldBeFalse();
    }

    [Fact]
    public void Package_StripsTagsAndCutsTheLexiconText()
    {
        var text = CompositionPackage.CleanLexicon(Full().Lexicon)!;

        text.ShouldStartWith("ἀ-δικία , -ας , ἡ,");
        text.ShouldNotContain("<");
        text.Length.ShouldBe(CompositionPackage.MaxLexiconLength);
        CompositionPackage.CleanLexicon("  <b></b> ").ShouldBeNull();
    }

    [Fact]
    public void Package_CandidatesDropTheEntryDuplicatesAndAmbiguityRows_AndAreCut()
    {
        var many = Enumerable.Range(1, 30).Select(i => Cand($"G{2000 + i}", "w" + i)).ToList();
        var entry = Full() with { Candidates = [Cand("G0093", "self"), ..many, Cand("G3624G", "οἶκος")] };

        var candidates = CompositionPackage.CandidatesOf(entry);

        candidates.Count.ShouldBe(CompositionPackage.MaxCandidates);
        candidates.ShouldNotContain(c => c.Key == "G0093");
        candidates.ShouldNotContain(c => c.Key == "G3624G");
        candidates.Select(c => c.Key).Distinct().Count().ShouldBe(candidates.Count);
        entry.AllowedKeys.ShouldContain("G3624G");
        entry.AllowedKeys.ShouldContain("G3624H");
        entry.AllowedKeys.ShouldNotContain("G0093");
        entry.AllowedKeys.ShouldNotContain("G2030");
    }

    [Fact]
    public void Package_SiblingsAreCut_AndAnExistingSetAndTheProblemAreSent()
    {
        var siblings = Enumerable.Range(1, 12).Select(i => new CompositionSibling($"G{3000 + i}", "s" + i)).ToList();
        var entry = Full() with
        {
            Siblings = siblings,
            Existing = new CompositionExistingSet("text-parse", "links", [new("G0094", null, "derivedFrom")]),
            Problem = "Part 1: key G9999 does not exist in the lexicon.",
        };

        using var doc = JsonDocument.Parse(CompositionPackage.Build(Greek, [entry]));
        var row = doc.RootElement.GetProperty("entries")[0];

        row.GetProperty("siblings").GetArrayLength().ShouldBe(CompositionPackage.MaxSiblings);
        row.GetProperty("existing").GetProperty("parts")[0].GetProperty("key").GetString().ShouldBe("G0094");
        row.GetProperty("problem").GetString().ShouldContain("G9999");
    }

    [Fact]
    public void Package_HebrewAndAramaicShareThePromptLanguage()
    {
        CompositionLanguage.PromptLanguage(Greek).ShouldBe("composition-greek");
        CompositionLanguage.PromptLanguage(Hebrew).ShouldBe("composition-hebrew");
        CompositionLanguage.PromptLanguage(Aramaic).ShouldBe("composition-hebrew");
        CompositionPackage.Build(Aramaic, [new("H7777", Aramaic, "x")]).ShouldStartWith("{\"lang\":\"hebrew\"");
    }

    // ---- prompts ----

    private static AgentPromptProvider Provider() => new(AgentPromptProvider.ResolveDirectory(new TestConfiguration(new Dictionary<string, string?>())));

    [Theory]
    [InlineData("composition-greek", "composition-greek-v2")]
    [InlineData("composition-hebrew", "composition-hebrew-v2")]
    public void Prompt_LoadsWithTheAnswerSchemaAndTheRules(string language, string version)
    {
        var prompt = Provider().Get(language);

        prompt.Version.ShouldBe(version);
        prompt.StaticPrefix.ShouldContain(AgentAnswerSchema.CompositionJson.Trim());
        prompt.StaticPrefix.ShouldNotContain(AgentAnswerSchema.Placeholder);
        AgentAnswerSchema.ForLanguage(language).ShouldBe(AgentAnswerSchema.CompositionJson);
        prompt.StaticPrefix.ShouldContain("Answer `unknown` rather than guess");
        prompt.StaticPrefix.ShouldContain("Precision over coverage");
        prompt.StaticPrefix.ShouldContain("Use only keys that are given");
        prompt.StaticPrefix.ShouldContain("Never invent a key");
        prompt.StaticPrefix.ShouldContain("ambiguous");
        prompt.StaticPrefix.ShouldContain("hedged");

        foreach (var kind in StrongsComposition.Kinds)
        {
            // every kind of the schema enum is explained for the language that may use it
            AgentAnswerSchema.CompositionJson.ShouldContain($"\"{kind}\"");
        }
    }

    [Theory]
    [InlineData("composition-greek")]
    [InlineData("composition-hebrew")]
    public void PromptV2_RequiresAnAnswerPerEntry_AndKeysForParts(string language)
    {
        var prompt = Provider().Get(language).StaticPrefix;

        prompt.ShouldContain("never skip an entry");
        prompt.ShouldContain("Never write `unknown`");
        prompt.ShouldContain("never an outcome");
        prompt.ShouldContain("Wrong:");
        prompt.ShouldContain("`parts: []`");
        Provider().GetVersion(language, language + "-v1").StaticPrefix.ShouldNotContain("never skip an entry");
    }

    [Fact]
    public void PromptV2_WrongExamplesAreRejected_ByTheUnchangedValidator()
    {
        Check(new CompositionInput("G1234", Greek, "x", Candidates: [Cand("G0575", "x")]),
            Answer("G1234", parts: [Part("prefix", "G0575", position: 1), Part("stem", form: "λαυσις", position: 2)])).Kind.ShouldNotBe(CompositionVerdictKind.Accept);
        Check(new CompositionInput("G1234", Greek, "x"), Answer("G1234", parts: [Part("compoundPart", form: "βαθυ-", position: 1)])).Kind.ShouldNotBe(CompositionVerdictKind.Accept);
        Check(new CompositionInput("G1234", Greek, "x"), Answer("G1234", parts: [Part("prefix", form: "τρι-", position: 1)])).Kind.ShouldNotBe(CompositionVerdictKind.Accept);
        Check(new CompositionInput("G1234", Greek, "x"), Answer("G1234", "unknown")).Kind.ShouldBe(CompositionVerdictKind.Accept);
    }

    [Fact]
    public void GreekPrompt_ListsEveryPrepositionKeyOfTheValidator_TheFormTable_AndTheExamples()
    {
        var prompt = Provider().Get("composition-greek").StaticPrefix;

        foreach (var key in new[] { "G0303", "G0473", "G0575", "G1223", "G1519", "G1537", "G1722", "G1909", "G2596", "G3326", "G3844", "G4012", "G4253", "G4314", "G4862", "G5228", "G5259G", CompositionAnswerValidator.EuPrefixKey })
        {
            prompt.ShouldContain(key);
        }

        foreach (var form in CompositionAnswerValidator.GreekPrefixForms)
        {
            prompt.ShouldContain(form);
        }

        prompt.ShouldContain("ἀ-");
        prompt.ShouldContain("G1342");
    }

    [Fact]
    public void GreekPromptExamples_PassTheValidator()
    {
        var ari = Ari("G1342");
        Check(ari, Answer("G0094", parts: [Part("prefix", form: "ἀ-", position: 1), Part("stem", "G1342", position: 2)])).Kind.ShouldBe(CompositionVerdictKind.Accept);
        Check(new CompositionInput("G0093", Greek, "x", Candidates: [Cand("G0094", "x")]), Answer("G0093", parts: [Part("derivedFrom", "G0094", position: 1)])).Kind.ShouldBe(CompositionVerdictKind.Accept);
        Check(new CompositionInput("G4901", Greek, "x", Candidates: [Cand("G4862", "x"), Cand("G1909", "x"), Cand("G3140", "x")]),
            Answer("G4901", parts: [Part("prefix", "G4862", position: 1), Part("prefix", "G1909", position: 2), Part("stem", "G3140", position: 3)])).Kind.ShouldBe(CompositionVerdictKind.Accept);
        Check(new CompositionInput("G1537", Greek, "x"), Answer("G1537", "primitive")).Kind.ShouldBe(CompositionVerdictKind.Accept);
    }

    [Fact]
    public void HebrewPrompt_ShowsTheKindsAndExamples()
    {
        var prompt = Provider().Get("composition-hebrew").StaticPrefix;

        prompt.ShouldContain("H4385");
        prompt.ShouldContain("H3789");
        prompt.ShouldContain("Aramaic word may name a Hebrew root");
        prompt.ShouldNotContain("| `stem` |");
        Check(new CompositionInput("H4385", Hebrew, "x", Candidates: [Cand("H3789", "x")]), Answer("H4385", parts: [Part("root", "H3789", position: 1)])).Kind.ShouldBe(CompositionVerdictKind.Accept);
        Check(new CompositionInput("H2222", Hebrew, "x"), Answer("H2222", parts: [Part("root", form: "שרף", position: 1)])).Kind.ShouldBe(CompositionVerdictKind.Accept);
    }

    [Fact]
    public void UserMessage_WrapsThePackageAndRepeatsTheRules()
    {
        var json = CompositionPackage.Build(Greek, [Full()]);
        var message = CompositionPrompt.UserMessage(json);

        message.ShouldContain(json);
        message.ShouldContain("candidate keys");
        message.ShouldContain("unknown");
        message.ShouldContain("G3624H");
        message.ShouldContain("from G0094");
    }

    [Fact]
    public void PromptLookups_DoNotMixTheCompositionAndTheOtherModes()
    {
        Provider().Get("greek").Version.ShouldNotStartWith("composition");
        Provider().Get("vocab-root-greek").Version.ShouldStartWith("vocab-root");
    }

    // ---- batch order ----

    private static CompositionSelectable Sel(string key, int language = Greek, bool name = false, long? priority = null, params CompositionCheckRef[] checks) =>
        new(key, language, name, checks, priority);

    [Fact]
    public void BatchOrder_PicksUncheckedEntriesOfTheLanguageWithoutProperNames()
    {
        var entries = new[]
        {
            Sel("G0003"), Sel("G0002", name: true), Sel("H0001", Hebrew), Sel("G0004", checks: new CompositionCheckRef("confirmed", "text-parse")),
            Sel("G0005", checks: new CompositionCheckRef("proposed", "ai")), Sel("G0001"),
        };

        CompositionBatchOrder.NextBatch(entries, Greek, 10).Select(e => e.Key).ShouldBe(["G0001", "G0003"]);
    }

    [Fact]
    public void BatchOrder_IncludeChecked_KeepsHumanSetsOut()
    {
        var entries = new[]
        {
            Sel("G0001", checks: new CompositionCheckRef("confirmed", "text-parse")),
            Sel("G0002", checks: new CompositionCheckRef("confirmed", "human")),
            Sel("G0003", checks: [new CompositionCheckRef("confirmed", "ai"), new CompositionCheckRef("proposed", "ai")]),
            Sel("G0004"),
        };

        CompositionBatchOrder.NextBatch(entries, Greek, 10, includeChecked: true).Select(e => e.Key).ShouldBe(["G0001", "G0003", "G0004"]);
    }

    [Fact]
    public void BatchOrder_IncludeChecked_KeepsVocabProposalsOut()
    {
        // vocab > proposed ai: an AI proposal must not take the proposal slot of a vocab set waiting for review
        var entries = new[]
        {
            Sel("G0001", checks: [new CompositionCheckRef("confirmed", "text-parse"), new CompositionCheckRef("proposed", "vocab")]),
            Sel("G0002", checks: new CompositionCheckRef("confirmed", "vocab")),
        };

        CompositionBatchOrder.NextBatch(entries, Greek, 10, includeChecked: true).Select(e => e.Key).ShouldBe(["G0002"]);
    }

    [Fact]
    public void BatchOrder_OrdersByPriorityThenKey_CutsToTheBatchAndSkipsSentKeys()
    {
        var entries = new[] { Sel("G0009"), Sel("G0001", priority: 5), Sel("G0002", priority: 1), Sel("G0003", priority: 5), Sel("G0004") };

        CompositionBatchOrder.Order(entries, Greek).Select(e => e.Key).ShouldBe(["G0002", "G0001", "G0003", "G0004", "G0009"]);
        CompositionBatchOrder.NextBatch(entries, Greek, 2).Select(e => e.Key).ShouldBe(["G0002", "G0001"]);
        CompositionBatchOrder.NextBatch(entries, Greek, 2, alreadySent: new HashSet<string> { "G0002", "G0001" }).Select(e => e.Key).ShouldBe(["G0003", "G0004"]);
        CompositionBatchOrder.NextBatch(entries, Greek, 0).ShouldBeEmpty();
    }

    [Fact]
    public void BatchOrder_AcceptsAnotherOrderThroughTheSeam()
    {
        var entries = new[] { Sel("G0001"), Sel("G0002"), Sel("G0003") };
        var reverse = Comparer<CompositionSelectable>.Create((a, b) => string.CompareOrdinal(b.Key, a.Key));

        CompositionBatchOrder.NextBatch(entries, Greek, 2, order: reverse).Select(e => e.Key).ShouldBe(["G0003", "G0002"]);
    }
}
