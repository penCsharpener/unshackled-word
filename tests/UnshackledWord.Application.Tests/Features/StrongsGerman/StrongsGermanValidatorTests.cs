using UnshackledWord.Application.Features.StrongsGerman;

namespace UnshackledWord.Application.Tests.Features.StrongsGerman;

/// <summary>Roadmap 0036.2: every rule of the pure validator of AI translations of Strong's texts.</summary>
public class StrongsGermanValidatorTests
{
    private const string Lexicon = "1) to create\n1a) (Qal) to shape, fashion (God) - see G1909, Gen 1:1\n2) to cut down";

    [Fact]
    public void Accepts_AFaithfulTranslation_AndReturnsTheCleanedText()
    {
        var verdict = StrongsGermanValidator.Check(Lexicon, "1) erschaffen  \r\n1a) (Qal) formen, gestalten (Gott) - siehe G1909, Gen 1:1\r\n\r\n2) abhauen");

        verdict.Ok.ShouldBeTrue(verdict.Reason);
        verdict.Text.ShouldBe("1) erschaffen\n1a) (Qal) formen, gestalten (Gott) - siehe G1909, Gen 1:1\n2) abhauen");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    public void Rejects_EmptyAnswers(string? german) => StrongsGermanValidator.Check(Lexicon, german).Reason.ShouldBe("Empty answer.");

    [Fact]
    public void Rejects_ATextOver20000Characters() =>
        StrongsGermanValidator.Check(new string('a', 8000), new string('b', 20_001)).Reason!.ShouldStartWith("Longer than");

    [Theory]
    [InlineData("1) <b>erschaffen</b>\n1a) (Qal) formen (G1909, Gen 1:1)\n2) abhauen")]
    [InlineData("1) erschaffen &amp; mehr\n1a) (Qal) formen (G1909, Gen 1:1)\n2) abhauen")]
    [InlineData("1) **erschaffen**\n1a) (Qal) formen (G1909, Gen 1:1)\n2) abhauen")]
    [InlineData("```\n1) erschaffen\n1a) (Qal) formen (G1909, Gen 1:1)\n2) abhauen\n```")]
    public void Rejects_LeftoverMarkup(string german) => StrongsGermanValidator.Check(Lexicon, german).Reason!.ShouldStartWith("Leftover markup");

    [Fact]
    public void Markup_IsFine_WhenTheEnglishHasItToo() =>
        StrongsGermanValidator.Check("a <i>word</i> that is long enough", "ein <i>Wort</i>, das lang genug ist").Ok.ShouldBeTrue();

    [Fact]
    public void Rejects_AChangedLineCount()
    {
        StrongsGermanValidator.Check(Lexicon, "1) erschaffen 1a) (Qal) formen (G1909, Gen 1:1) 2) abhauen").Reason!.ShouldStartWith("The line breaks changed");
        StrongsGermanValidator.Check("one two three four five six", "eins zwei\ndrei vier fünf sechs").Reason!.ShouldStartWith("The line breaks changed");
    }

    [Fact]
    public void Rejects_ALengthRatioOutsideTheBand()
    {
        var english = "a primitive root; to create, shape and form something new";

        StrongsGermanValidator.Check(english, "erschaffen").Reason!.ShouldStartWith("Length ratio");
        StrongsGermanValidator.Check(english, new string('x', english.Length * 3 + 1)).Reason!.ShouldStartWith("Length ratio");
        StrongsGermanValidator.Check(english, "eine Urwurzel; erschaffen, formen und gestalten").Ok.ShouldBeTrue();
    }

    [Fact]
    public void ShortEnglish_IsOnlyCappedInLength()
    {
        StrongsGermanValidator.Check("from H1254", "von H1254").Ok.ShouldBeTrue();
        StrongsGermanValidator.Check("from H1254", "von H1254 " + new string('x', 130)).Reason!.ShouldStartWith("A short English text");
    }

    [Theory]
    [InlineData("von G1909 und G2476", true)]
    [InlineData("von G2476 und G1909", true)]
    [InlineData("von G1909", false)]
    [InlineData("von G1909 und G2476 und G3000", false)]
    [InlineData("von G1909 und G2477", false)]
    [InlineData("von H1909 und G2476", false)]
    public void StrongsNumbers_MustMatchAsAMultiset(string german, bool ok)
    {
        var verdict = StrongsGermanValidator.Check("from G1909 and G2476", german);

        verdict.Ok.ShouldBe(ok, verdict.Reason);

        if (!ok)
        {
            verdict.Reason!.ShouldStartWith("Strong's numbers differ");
        }
    }

    [Fact]
    public void StrongsNumbers_KeepTheLetterAndCountRepeats()
    {
        StrongsGermanValidator.Check("see H1254A and H1254A again", "siehe H1254A und H1254A nochmals").Ok.ShouldBeTrue();
        StrongsGermanValidator.Check("see H1254A and H1254A again", "siehe H1254 und H1254A nochmals").Reason!.ShouldStartWith("Strong's numbers differ");
    }

    [Fact]
    public void References_MustMatch()
    {
        StrongsGermanValidator.Check("used in Gen 1:1 and Ps 8:4-6 often", "gebraucht in Gen 1:1 und Ps 8:4-6 oft").Ok.ShouldBeTrue();
        StrongsGermanValidator.Check("used in Gen 1:1 and Ps 8:4-6 often", "gebraucht in Gen 1:2 und Ps 8:4-6 oft").Reason!.ShouldStartWith("Bible references differ");
        StrongsGermanValidator.Check("used in Gen 1:1 and Ps 8:4-6 often", "gebraucht in Gen und Ps 8:4-6 oft").Reason!.ShouldStartWith("Bible references differ");
    }

    [Fact]
    public void GreekAndHebrewWords_MustBeKept()
    {
        const string english = "ἀδικία: injustice, בָּרָא to create; see ἀδικία";

        StrongsGermanValidator.Check(english, "ἀδικία: Ungerechtigkeit, בָּרָא erschaffen; siehe ἀδικία").Ok.ShouldBeTrue();
        StrongsGermanValidator.Check(english, "adikia: Ungerechtigkeit, בָּרָא erschaffen; siehe ἀδικία").Reason!.ShouldStartWith("Greek or Hebrew words differ");
        StrongsGermanValidator.Check(english, "ἀδικία: Ungerechtigkeit, בָּרָא erschaffen; siehe ἀδικία (δίκη)").Reason!.ShouldStartWith("Greek or Hebrew words differ");
        StrongsGermanValidator.Check(english, "ἀδικία: Ungerechtigkeit, ברא erschaffen; siehe ἀδικία").Reason!.ShouldStartWith("Greek or Hebrew words differ");
    }

    [Fact]
    public void GreekWords_AreComparedAfterUnicodeNormalisation()
    {
        var composed = "ά".Normalize(System.Text.NormalizationForm.FormC);
        var decomposed = "ά".Normalize(System.Text.NormalizationForm.FormD);

        StrongsGermanValidator.Check($"the word {composed}ndra is a man", $"das Wort {decomposed}ndra ist ein Mann").Ok.ShouldBeTrue();
    }

    [Fact]
    public void Rejects_AnUnchangedCopy() =>
        StrongsGermanValidator.Check(Lexicon, Lexicon).Reason.ShouldBe("The answer is the unchanged English text.");
}
