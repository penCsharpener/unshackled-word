using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Domain.Tests.Model.StrongsGerman;

/// <summary>Roadmap 0036: key rules of <c>StrongsGermanTexts</c> (same as the CHECK constraints of migration 0064), source hash and the line-keeping lexicon cleaner.</summary>
public class StrongsGermanTextTests
{
    [Theory]
    [InlineData("lexicon", "H1254A", true)]
    [InlineData("lexicon", "G20194", true)]
    [InlineData("lexicon", "G1521", true)]
    [InlineData("derivation", "H1254", true)]
    [InlineData("strongsDef", "G1521", true)]
    [InlineData("kjvDef", "H0430", true)]
    [InlineData("derivation", "H1254A", false)]
    [InlineData("lexicon", "G26", false)]
    [InlineData("lexicon", "g1521", false)]
    [InlineData("gloss", "G1521", false)]
    [InlineData(null, "G1521", false)]
    [InlineData("lexicon", null, false)]
    public void IsValidKey_FollowsTheConstraints(string? kind, string? key, bool expected)
    {
        StrongsGermanText.IsValidKey(kind, key).ShouldBe(expected);
    }

    [Fact]
    public void HashSource_IsLowerHexSha256_AndNullForEmpty()
    {
        StrongsGermanText.HashSource("abc").ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        StrongsGermanText.HashSource("").ShouldBeNull();
        StrongsGermanText.HashSource(null).ShouldBeNull();
        StrongsGermanText.IsValidHash(StrongsGermanText.HashSource("x")).ShouldBeTrue();
        StrongsGermanText.IsValidHash("ABC").ShouldBeFalse();
    }

    [Theory]
    [InlineData(2, 1521, null, "G1521")]
    [InlineData(2, 20194, null, "G20194")]
    [InlineData(0, 1254, "A", "H1254A")]
    [InlineData(1, 426, null, "H0426")]
    public void LexiconKey_MatchesTheGeneratedColumn(int languageId, int number, string? extra, string expected)
    {
        StrongsGermanText.LexiconKey(languageId, number, extra).ShouldBe(expected);
    }

    [Fact]
    public void DictionaryKey_IsTheBaseNumber()
    {
        StrongsGermanText.DictionaryKey(true, 1).ShouldBe("H0001");
        StrongsGermanText.DictionaryKey(false, 1521).ShouldBe("G1521");
    }

    [Fact]
    public void CleanLines_TurnsBreaksIntoLines_AndStripsTheOtherMarkup()
    {
        LexiconTextCleaner.CleanLines("1) to create<br>1a) (Qal) to <b>shape</b><br/><br/>see <ref='Gen.1.1'>Gen 1:1</ref> &amp; more")
            .ShouldBe(("1) to create\n1a) (Qal) to shape\nsee Gen 1:1 & more", false));
    }

    [Fact]
    public void CleanLines_ShortensAtAWordOrLineBoundary()
    {
        var (text, truncated) = LexiconTextCleaner.CleanLines("alpha beta<br>gamma delta", 14);

        truncated.ShouldBeTrue();
        text.ShouldBe("alpha beta…");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" <br> ")]
    public void CleanLines_EmptyInput_ReturnsEmpty(string? raw)
    {
        LexiconTextCleaner.CleanLines(raw).ShouldBe((string.Empty, false));
    }
}
