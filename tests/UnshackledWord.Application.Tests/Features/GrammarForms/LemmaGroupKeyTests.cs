using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class LemmaGroupKeyTests
{
    [Theory]
    [InlineData("G3089", "G3089")]
    [InlineData("H6965B", "H6965")]
    [InlineData("H6965I", "H6965")]
    [InlineData("G18", "G0018")]
    [InlineData("g0018", "G0018")]
    [InlineData("H1254A", "H1254")]
    public void BaseOf_DropsTheMeaningLetter(string strongs, string expected) =>
        LemmaGroupKey.BaseOf(strongs).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("X123")]
    [InlineData("G")]
    [InlineData("G0000")]
    [InlineData("G123456")]
    [InlineData("G12-3")]
    public void BaseOf_IsNullForNoStrongsNumber(string? strongs) =>
        LemmaGroupKey.BaseOf(strongs).ShouldBeNull();

    [Fact]
    public void Create_JoinsMeaningVariantsOfOneLemma()
    {
        var a = LemmaGroupKey.Create("H6965B", "קוּם", MorphologyKey.Verb);
        var b = LemmaGroupKey.Create("H6965I", "קוּם", MorphologyKey.Verb);

        a.ShouldNotBeNull();
        a.ShouldBe(b);
        a.Value.Format().ShouldBe("H6965 קוּם");
    }

    [Fact]
    public void Create_SeparatesPartsOfSpeech() =>
        LemmaGroupKey.Create("G2453", "Ἰουδαῖος", MorphologyKey.Noun).ShouldNotBe(LemmaGroupKey.Create("G2453", "Ἰουδαῖος", MorphologyKey.Adjective));

    [Fact]
    public void Create_IsNullWithoutLemmaOrPartOfSpeech()
    {
        LemmaGroupKey.Create("G3089", " ", MorphologyKey.Verb).ShouldBeNull();
        LemmaGroupKey.Create("G3089", "λύω", null).ShouldBeNull();
        LemmaGroupKey.Create("—", "λύω", MorphologyKey.Verb).ShouldBeNull();
    }

    [Fact]
    public void Create_ComposesTheLemma() =>
        LemmaGroupKey.Create("G3089", "λύω", MorphologyKey.Verb)!.Value.Lemma.ShouldBe("λύω");

    [Theory]
    [InlineData("N-PRI", MorphologyKey.Noun)]
    [InlineData("N-LI", MorphologyKey.Noun)]
    [InlineData("A-NUI", MorphologyKey.Adjective)]
    [InlineData("N-NSM", MorphologyKey.Noun)]
    [InlineData("V-AAI-3S", MorphologyKey.Verb)]
    [InlineData("CONJ", MorphologyKey.Conjunction)]
    [InlineData("P-1NS", MorphologyKey.Pronoun)]
    public void GroupPartOfSpeech_PutsIndeclinableNominalsIntoTheirFamily(string code, string expected) =>
        LemmaGroupKey.GroupPartOfSpeech(code, GreekMorphologyDecoder.Decode(code)).ShouldBe(expected);

    [Fact]
    public void AssignLemmaKeys_GivesThePlainKeyToTheMostFrequentPartOfSpeech()
    {
        var noun = new LemmaGroupKey("G2453", "Ἰουδαῖος", MorphologyKey.Noun);
        var adjective = new LemmaGroupKey("G2453", "Ἰουδαῖος", MorphologyKey.Adjective);
        var verb = new LemmaGroupKey("G3089", "λύω", MorphologyKey.Verb);

        var keys = LemmaGroupKey.AssignLemmaKeys([
            KeyValuePair.Create(adjective, 13),
            KeyValuePair.Create(noun, 100),
            KeyValuePair.Create(noun, 84),
            KeyValuePair.Create(verb, 44),
        ]);

        keys[noun].ShouldBe("G2453 Ἰουδαῖος");
        keys[adjective].ShouldBe("G2453 Ἰουδαῖος (adjective)");
        keys[verb].ShouldBe("G3089 λύω");
    }

    [Fact]
    public void AssignLemmaKeys_BreaksTiesByPartOfSpeech()
    {
        var adverb = new LemmaGroupKey("G4250", "πρίν", MorphologyKey.Adverb);
        var preposition = new LemmaGroupKey("G4250", "πρίν", MorphologyKey.Preposition);

        var keys = LemmaGroupKey.AssignLemmaKeys([KeyValuePair.Create(preposition, 6), KeyValuePair.Create(adverb, 6)]);

        keys[adverb].ShouldBe("G4250 πρίν");
        keys[preposition].ShouldBe("G4250 πρίν (preposition)");
    }
}
