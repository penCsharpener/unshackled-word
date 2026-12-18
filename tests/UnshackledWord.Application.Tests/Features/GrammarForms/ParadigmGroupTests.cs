using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class ParadigmGroupTests
{
    [Theory]
    [InlineData("V-AAI-3S", ParadigmGroup.Finite)]
    [InlineData("V-2AAI-3S", ParadigmGroup.Finite)]
    [InlineData("V-AAS-2P", ParadigmGroup.Finite)]
    [InlineData("V-PAO-3S", ParadigmGroup.Finite)]
    [InlineData("V-AAM-2S", ParadigmGroup.Imperative)]
    [InlineData("V-AAN", ParadigmGroup.Infinitive)]
    [InlineData("V-RPP-NSN", ParadigmGroup.Participle)]
    [InlineData("V-PNI-3S", ParadigmGroup.Finite)]
    [InlineData("N-NSM", ParadigmGroup.Nominal)]
    [InlineData("N-GSM-T", ParadigmGroup.Nominal)]
    [InlineData("A-ASN-C", ParadigmGroup.Nominal)]
    [InlineData("N-PRI", ParadigmGroup.Indeclinable)]
    [InlineData("N-LI", ParadigmGroup.Indeclinable)]
    [InlineData("A-NUI", ParadigmGroup.Indeclinable)]
    [InlineData("T-NSM", ParadigmGroup.Article)]
    [InlineData("P-1NS", ParadigmGroup.Pronoun)]
    [InlineData("S-1SGSN", ParadigmGroup.Pronoun)]
    [InlineData("F-3ASM", ParadigmGroup.Pronoun)]
    [InlineData("CONJ", ParadigmGroup.Indeclinable)]
    [InlineData("CONJ + G1565", ParadigmGroup.Indeclinable)]
    [InlineData("PREP", ParadigmGroup.Indeclinable)]
    [InlineData("ADV-C", ParadigmGroup.Indeclinable)]
    [InlineData("PRT", ParadigmGroup.Indeclinable)]
    [InlineData("INJ", ParadigmGroup.Indeclinable)]
    public void Of_MapsGreekCodes(string code, string expected) =>
        ParadigmGroup.Of(GreekMorphologyDecoder.Decode(code)).ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("V")]
    [InlineData("V-AAI")]
    [InlineData("V-AAP")]
    [InlineData("V-XAI-3S")]
    [InlineData("N")]
    [InlineData("T")]
    [InlineData("Z-NSM")]
    public void Of_IsNullWhenATableKeyIsMissing(string code) =>
        ParadigmGroup.Of(GreekMorphologyDecoder.Decode(code)).ShouldBeNull();

    [Theory]
    [InlineData("Vqw3mp", ParadigmGroup.Finite)]
    [InlineData("Vqp3ms", ParadigmGroup.Finite)]
    [InlineData("Vhv2ms", ParadigmGroup.Imperative)]
    [InlineData("Vqc", ParadigmGroup.Infinitive)]
    [InlineData("Vqa", ParadigmGroup.Infinitive)]
    [InlineData("Vqrmsa", ParadigmGroup.Participle)]
    [InlineData("Ncmsa", ParadigmGroup.Nominal)]
    public void Of_MapsHebrewRootCodes(string code, string expected) =>
        ParadigmGroup.Of(HebrewMorphologyDecoder.Decode("H" + code).Root).ShouldBe(expected);
}
