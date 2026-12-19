using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

/// <summary>Roadmap 0037.6b: the rules of added forms (code vs part of speech and decoder, letters, variant, suffix) and the refusals of the service.</summary>
public class GrammarFormAdditionTests
{
    private static LemmaGroupInfo Group(string language, string key, string partOfSpeech, params string[] variants) =>
        new(7, language, key, key.Split(' ')[0], key.Split(' ')[1], key.Split(' ')[1], "", "", null, partOfSpeech, variants, 10, 0, 0, 0);

    private static readonly LemmaGroupInfo Luo = Group("grc", "G3089 λύω", MorphologyKey.Verb, "G3089");
    private static readonly LemmaGroupInfo Logos = Group("grc", "G3056 λόγος", MorphologyKey.Noun, "G3056");
    private static readonly LemmaGroupInfo Qum = Group("hbo", "H6965 קוּם", MorphologyKey.Verb, "H6965B", "H6965I");

    [Fact]
    public void GreekVerbForm_IsAccepted()
    {
        var candidate = GrammarFormAdditionRules.Check(Luo, null, " V-PAI-1P ", null, " λύομεν ", out var error);

        error.ShouldBeNull();
        candidate.ShouldNotBeNull();
        candidate.Strongs.ShouldBe("G3089");
        candidate.Code.ShouldBe("V-PAI-1P");
        candidate.Suffix.ShouldBe("");
        candidate.Form.ShouldBe("λύομεν");
        candidate.FormKey.ShouldBe("λύομεν");
        candidate.ParadigmGroup.ShouldBe(ParadigmGroup.Finite);
        candidate.Keys.Person.ShouldBe(MorphologyKey.First);
        candidate.Keys.Number.ShouldBe(MorphologyKey.Plural);
    }

    [Theory]
    [InlineData("N-NSM")]    // noun code for a verb
    [InlineData("XYZ")]      // not a code
    [InlineData("")]
    public void CodeThatDoesNotFitTheVerb_IsRefused(string code)
    {
        GrammarFormAdditionRules.Check(Luo, null, code, null, "λύομεν", out var error).ShouldBeNull();
        error.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void NounCode_FitsANoun()
    {
        GrammarFormAdditionRules.Check(Logos, null, "N-DPM", null, "λόγοις", out _).ShouldNotBeNull();
        GrammarFormAdditionRules.Check(Logos, null, "V-PAI-1P", null, "λόγοις", out var error).ShouldBeNull();
        error!.ShouldContain("Wortart");
    }

    [Theory]
    [InlineData("lyomen")]       // Latin
    [InlineData("λύoμεν")]       // Latin o in Greek
    [InlineData("λύομεν λύω")]   // two words
    [InlineData("λύομεν.")]      // punctuation
    [InlineData("קָם")]          // Hebrew in a Greek group
    [InlineData("12")]
    public void ForeignLetters_AreRefused(string form)
    {
        GrammarFormAdditionRules.Check(Luo, null, "V-PAI-1P", null, form, out var error).ShouldBeNull();
        error!.ShouldContain("griechische");
    }

    [Fact]
    public void ElisionApostrophe_IsGreek() => GrammarFormAdditionRules.IsLettersOf("ἀλλ’", hebrew: false).ShouldBeTrue();

    [Fact]
    public void GreekForm_HasNoSuffix() => GrammarFormAdditionRules.Check(Luo, null, "V-PAI-1P", "3ms", "λύομεν", out _).ShouldBeNull();

    [Fact]
    public void VariantOutsideTheGroup_IsRefused() => GrammarFormAdditionRules.Check(Luo, "G3090", "V-PAI-1P", null, "λύομεν", out _).ShouldBeNull();

    [Fact]
    public void HebrewForm_NeedsAVariantWhenTheGroupHasSeveral()
    {
        GrammarFormAdditionRules.Check(Qum, null, "Vqp3ms", null, "קָם", out var error).ShouldBeNull();
        error!.ShouldContain("H6965B");

        var candidate = GrammarFormAdditionRules.Check(Qum, "H6965B", "Vqp3ms", null, "קָ֥ם", out error);
        error.ShouldBeNull();
        candidate!.Form.ShouldBe("קָם");   // without cantillation, as the rebuild shows Hebrew forms
        candidate.FormKey.ShouldBe("קָם");
        candidate.Keys.Stem.ShouldBe("qal");
    }

    [Theory]
    [InlineData("3ms", true)]
    [InlineData("1cp", true)]
    [InlineData("3x", false)]
    [InlineData("ms", false)]
    public void HebrewSuffix_IsChecked(string suffix, bool ok) =>
        (GrammarFormAdditionRules.Check(Qum, "H6965B", "Vqp3ms", suffix, "קָמוֹ", out _) is not null).ShouldBe(ok);

    [Theory]
    [InlineData("λύω")]     // Greek in a Hebrew group
    [InlineData("קָם־")]    // maqaf
    [InlineData("קם׃")]     // sof pasuq
    public void HebrewForm_RefusesForeignLettersAndPunctuation(string form) =>
        GrammarFormAdditionRules.Check(Qum, "H6965B", "Vqp3ms", null, form, out _).ShouldBeNull();

    [Fact]
    public void HebrewSuffixSegment_IsNoFormCode() => GrammarFormAdditionRules.Check(Qum, "H6965B", "Sp3ms", null, "וֹ", out _).ShouldBeNull();

    [Fact]
    public void ToRow_IsAnAddedRowWithoutOccurrences()
    {
        var row = GrammarFormAdditionRules.ToRow(new GrammarFormAddition(1, "G3089 λύω", "G3089", "V-PAI-1P", "", "λύομεν", "λύομεν", "", null, default, default), "grc");

        row.ShouldNotBeNull();
        row.Corpus.ShouldBe(LemmaFormCorpus.Added);
        row.Status.ShouldBe(LemmaFormStatus.Confirmed);
        row.Occurrences.ShouldBe(0);
        row.Suffix.ShouldBeNull();
        row.Spellings.ShouldBeEmpty();
        row.ParadigmGroup.ShouldBe(ParadigmGroup.Finite);

        GrammarFormAdditionRules.ToRow(new GrammarFormAddition(2, "H6965 קוּם", "H6965B", "Vqp3ms", "3ms", "קָמוֹ", "קָמוֹ", "", null, default, default), "hbo")!
            .Suffix.ShouldBe("3ms");
    }

    [Theory]
    [InlineData(1, "belegt (1 Stelle)")]
    [InlineData(3, "belegt (3 Stellen)")]
    public void AttestedMessage_CarriesTheCount(int count, string message) => GrammarFormAdditionRules.AttestedMessage(count).ShouldBe(message);

    private static (GrammarFormAdditionService Service, IGrammarFormAdditionRepository Repository) Service()
    {
        var repository = Substitute.For<IGrammarFormAdditionRepository>();
        var groups = Substitute.For<ILemmaFormsReadRepository>();
        groups.FindGroupAsync(Luo.LemmaKey, Arg.Any<CancellationToken>()).Returns(Luo);

        return (new GrammarFormAdditionService(repository, groups), repository);
    }

    [Fact]
    public async Task AttestedForm_IsRefusedWithTheCount()
    {
        var (service, repository) = Service();
        repository.CountAttestedAsync(Luo.Id, "V-PAI-3S", "", "λύει", Arg.Any<CancellationToken>()).Returns(1);

        var result = await service.AddAsync(Luo.LemmaKey, null, "V-PAI-3S", null, "λύει", null, 1, null, TestContext.Current.CancellationToken);

        result.Outcome.ShouldBe(GrammarFormAdditionOutcome.Attested);
        result.Message.ShouldBe("belegt (1 Stelle)");
        await repository.DidNotReceiveWithAnyArgs().InsertAsync(default!, default!, default!, default, default);
    }

    [Fact]
    public async Task DuplicateForm_IsRefused()
    {
        var (service, repository) = Service();
        var existing = new GrammarFormAddition(5, Luo.LemmaKey, "G3089", "V-PAI-1P", "", "λύομεν", "λύομεν", "", null, default, default);
        repository.FindDuplicateAsync(Luo.LemmaKey, "V-PAI-1P", "", "λύομεν", null, Arg.Any<CancellationToken>()).Returns(existing);

        var result = await service.AddAsync(Luo.LemmaKey, null, "V-PAI-1P", null, "λύομεν", null, 1, null, TestContext.Current.CancellationToken);

        result.Outcome.ShouldBe(GrammarFormAdditionOutcome.Duplicate);
        await repository.DidNotReceiveWithAnyArgs().InsertAsync(default!, default!, default!, default, default);
    }

    [Fact]
    public async Task NewForm_IsInserted()
    {
        var (service, repository) = Service();

        var result = await service.AddAsync(Luo.LemmaKey, null, "V-PAI-1P", null, "λύομεν", " Standardparadigma ", 3, null, TestContext.Current.CancellationToken);

        result.Outcome.ShouldBe(GrammarFormAdditionOutcome.Saved);
        await repository.Received(1).InsertAsync(Luo.LemmaKey, Arg.Is<GrammarFormAdditionCandidate>(c => c.Code == "V-PAI-1P" && c.FormKey == "λύομεν"), "Standardparadigma", 3, null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnknownLemmaOrId_IsNotFound()
    {
        var (service, _) = Service();

        (await service.AddAsync("G9999 x", null, "V-PAI-1P", null, "λύομεν", null, 1, null, TestContext.Current.CancellationToken)).Outcome.ShouldBe(GrammarFormAdditionOutcome.NotFound);
        (await service.DeleteAsync(42, 1, TestContext.Current.CancellationToken)).Outcome.ShouldBe(GrammarFormAdditionOutcome.NotFound);
    }
}
