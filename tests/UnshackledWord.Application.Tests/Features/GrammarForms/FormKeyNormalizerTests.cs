using System.Text;
using UnshackledWord.Application.Features.GrammarForms;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class FormKeyNormalizerTests
{
    [Theory]
    [InlineData("λῦσαι.¶", "λῦσαι")]
    [InlineData("λυθήσεται,", "λυθήσεται")]
    [InlineData("ὠρχήσασθε,¶¬", "ὠρχήσασθε")]
    [InlineData("[[Πάντα", "Πάντα")]
    [InlineData("τί;", "τί")]
    [InlineData("αὐτοῦ·", "αὐτοῦ")]
    [InlineData("μαράνα  θά.¶", "μαράνα θά")]
    public void Display_RemovesPunctuationAndParagraphMarks(string raw, string expected) =>
        FormKeyNormalizer.Display(raw).ShouldBe(expected);

    [Theory]
    [InlineData("ἀπέστειλέν", "ἀπέστειλεν")]
    [InlineData("ἄνθρωπός", "ἄνθρωπος")]
    public void Key_MergesTheEncliticAccentIntoTheSingleAccentSpelling(string doubled, string single) =>
        FormKeyNormalizer.Key(doubled, LemmaLanguage.Greek).ShouldBe(FormKeyNormalizer.Key(single, LemmaLanguage.Greek));

    [Theory]
    [InlineData("ἀπέστειλεν")]
    [InlineData("λῦσαι")]
    public void Key_LeavesSingleAccentWordsAlone(string word) =>
        FormKeyNormalizer.Key(word, LemmaLanguage.Greek).ShouldBe(word.ToLowerInvariant());

    [Fact]
    public void Display_KeepsTheElisionMark() =>
        FormKeyNormalizer.Display("ἀλλ᾽").ShouldBe("ἀλλ᾽");

    [Fact]
    public void Display_ComposesCanonicallyEqualSpellings()
    {
        // ά with oxia (U+1F71) and with tonos (U+03AC) look the same; ᾳ as α + combining ypogegrammeni.
        FormKeyNormalizer.Display("λάβε").ShouldBe(FormKeyNormalizer.Display("λάβε"));
        FormKeyNormalizer.Display("τᾳ").ShouldBe("τᾳ");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(".¶")]
    [InlineData(null)]
    public void Display_IsEmptyWhenNothingIsLeft(string? raw) =>
        FormKeyNormalizer.Display(raw).ShouldBeEmpty();

    [Theory]
    [InlineData("τὸν", "τόν")]
    [InlineData("Τὸν", "τόν")]
    [InlineData("καὶ", "καί")]
    [InlineData("Ἐν", "ἐν")]
    [InlineData("λῦσαι.¶", "λῦσαι")]
    public void Key_MergesGraveWithAcuteAndCapitals(string raw, string expected) =>
        FormKeyNormalizer.Key(raw, LemmaLanguage.Greek).ShouldBe(expected.Normalize(NormalizationForm.FormC));

    [Fact]
    public void Key_KeepsMovableNuApart() =>
        FormKeyNormalizer.Key("ἐστίν", LemmaLanguage.Greek).ShouldNotBe(FormKeyNormalizer.Key("ἐστί", LemmaLanguage.Greek));

    [Fact]
    public void Key_KeepsEnclicticAndAccentedFormsApart() =>
        FormKeyNormalizer.Key("ἐστιν", LemmaLanguage.Greek).ShouldNotBe(FormKeyNormalizer.Key("ἐστὶν", LemmaLanguage.Greek));

    [Fact]
    public void Key_KeepsElisionApartFromTheFullForm() =>
        FormKeyNormalizer.Key("ἀλλ᾽", LemmaLanguage.Greek).ShouldNotBe(FormKeyNormalizer.Key("ἀλλά", LemmaLanguage.Greek));

    [Fact]
    public void Key_HebrewDropsAccentsButKeepsVowels()
    {
        // יֵּלֵֽדוּ with meteg (U+05BD) and with an atnah (U+0591) is the same form as without; the vowels stay.
        var plain = "יֵּלֵדוּ";
        FormKeyNormalizer.Key("יֵּלֵֽדוּ", LemmaLanguage.Hebrew).ShouldBe(plain.Normalize(NormalizationForm.FormC));
        FormKeyNormalizer.Key("יֵּלֵ֑דוּ", LemmaLanguage.Hebrew).ShouldBe(plain.Normalize(NormalizationForm.FormC));
        FormKeyNormalizer.Key("יֵּלֵדוּ", LemmaLanguage.Hebrew).ShouldNotBe(FormKeyNormalizer.Key("ילדו", LemmaLanguage.Hebrew));
    }

    [Fact]
    public void Key_GreekKeepsEveryOtherDiacritic() =>
        FormKeyNormalizer.Key("ἦν", LemmaLanguage.Greek).ShouldNotBe(FormKeyNormalizer.Key("ἤν", LemmaLanguage.Greek));
}
