using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class GreekFormsBuilderTests
{
    private static readonly IReadOnlyDictionary<string, LemmaLexiconEntry> Lexicon = new Dictionary<string, LemmaLexiconEntry>
    {
        ["G3089"] = new("G3089", "luō", "to loose"),
    };

    private static GrammarFormsBuild Build(params GreekWordFormSource[] sources) => GreekFormsBuilder.Build(sources, GreekMorphologyDecoder.Decode, Lexicon);

    [Fact]
    public void SpellingsWithPunctuation_AreOneRow()
    {
        var build = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι", 4),
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι.¶", 1));

        var form = build.Forms.ShouldHaveSingleItem();
        form.Form.ShouldBe("λῦσαι");
        form.Spellings.ShouldBeEmpty();
        form.Occurrences.ShouldBe(5);
        form.ParadigmGroup.ShouldBe(ParadigmGroup.Infinitive);
        form.Keys.Tense.ShouldBe(MorphologyKey.Aorist);
        form.Corpus.ShouldBe(LemmaFormCorpus.Nt);
        form.Status.ShouldBe(LemmaFormStatus.Confirmed);
    }

    [Fact]
    public void DoubleAccentSpelling_MergesIntoTheSingleAccentForm()
    {
        var build = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAI-3S", "ἀπέστειλέν", 18),
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAI-3S", "ἀπέστειλεν", 3));

        var form = build.Forms.ShouldHaveSingleItem();
        form.Form.ShouldBe("ἀπέστειλεν");
        form.Spellings.ShouldBe(["ἀπέστειλέν"]);
        form.Occurrences.ShouldBe(21);
    }

    [Fact]
    public void DoubleAccentSpelling_IsShownWhenItIsTheOnlyOne()
    {
        var build = Build(new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAI-3S", "ἀπέστειλέν", 2));

        var form = build.Forms.ShouldHaveSingleItem();
        form.Form.ShouldBe("ἀπέστειλέν");
        form.Spellings.ShouldBeEmpty();
    }

    [Fact]
    public void GraveAndCapitalSpellings_AreListedUnderTheMostFrequentOne()
    {
        var build = Build(
            new GreekWordFormSource("G3588", "ὁ", "ο", "T-ASM", "τὸν", 1000),
            new GreekWordFormSource("G3588", "ὁ", "ο", "T-ASM", "τόν", 600),
            new GreekWordFormSource("G3588", "ὁ", "ο", "T-ASM", "Τὸν", 38));

        var form = build.Forms.ShouldHaveSingleItem();
        form.Form.ShouldBe("τὸν");
        form.Spellings.ShouldBe(["τόν", "Τὸν"]);
        form.Occurrences.ShouldBe(1638);
    }

    [Fact]
    public void TheSameSpellingWithTwoCodes_IsTwoRows()
    {
        var build = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAS-1S", "λύσω", 1),
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-FAI-1S", "λύσω", 1));

        build.Forms.Select(f => f.Code).ShouldBe(["V-AAS-1S", "V-FAI-1S"]);
    }

    [Fact]
    public void Group_CarriesLexiconCountsAndVariants()
    {
        var build = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι", 5),
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAI-3S", "ἔλυσεν", 1));

        var group = build.Groups.ShouldHaveSingleItem();
        group.LemmaKey.ShouldBe("G3089 λύω");
        group.Language.ShouldBe(LemmaLanguage.Greek);
        group.BaseStrongs.ShouldBe("G3089");
        group.PartOfSpeech.ShouldBe(MorphologyKey.Verb);
        group.Transliteration.ShouldBe("luō");
        group.Gloss.ShouldBe("to loose");
        group.Variants.ShouldBe(["G3089"]);
        group.CountNt.ShouldBe(6);
        build.Forms.ShouldAllBe(f => f.LemmaKey == "G3089 λύω");
    }

    [Fact]
    public void MeaningVariants_AreOneGroup_PartsOfSpeechAreNot()
    {
        var build = Build(
            new GreekWordFormSource("G2453", "Ἰουδαῖος", "ιουδαιος", "N-NPM", "Ἰουδαῖοι", 100),
            new GreekWordFormSource("G2453", "Ἰουδαῖος", "ιουδαιος", "A-NSM", "Ἰουδαῖος", 13),
            new GreekWordFormSource("G9999A", "λέγω", "λεγω", "V-PAI-1S", "λέγω", 2),
            new GreekWordFormSource("G9999B", "λέγω", "λεγω", "V-PAI-3S", "λέγει", 3));

        build.Groups.Select(g => g.LemmaKey).ShouldBe(["G2453 Ἰουδαῖος", "G2453 Ἰουδαῖος (adjective)", "G9999 λέγω"]);
        build.Groups.Single(g => g.BaseStrongs == "G9999").Variants.ShouldBe(["G9999A", "G9999B"]);
        build.Forms.Single(f => f.Code == "V-PAI-3S").Strongs.ShouldBe("G9999B");
    }

    [Fact]
    public void UndecodableCodesAndEmptyForms_AreSkippedAndCounted()
    {
        var build = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι", 5),
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAP", "λύσας", 2),
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", ".¶", 1),
            new GreekWordFormSource("X1", "λύω", "λυω", "V-AAN", "λῦσαι", 3));

        build.Forms.ShouldHaveSingleItem().Occurrences.ShouldBe(5);
        build.SkippedWords.ShouldBe(6);
        build.SkippedCodes.ShouldBe(["V-AAP"]);
        build.Groups.ShouldHaveSingleItem().CountNt.ShouldBe(5);
    }

    [Fact]
    public void MissingLexiconEntry_LeavesTransliterationAndGlossEmpty() =>
        Build(new GreekWordFormSource("G0001", "Α", "α", "N-LI", "Α", 4)).Groups.ShouldHaveSingleItem().Gloss.ShouldBeEmpty();

    private static GreekWordFormSource Lxx(string strongs, string lemma, string code, string greek, int count, string status) =>
        new(strongs, lemma, GreekFormsBuilder.StripDiacritics(lemma), code, greek, count, LemmaFormCorpus.Lxx, status);

    [Fact]
    public void LxxWords_LandInTheNtGroup_WithTheirStatus_AndKeepTheNtRows()
    {
        var nt = Build(new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι", 5));
        var both = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι", 5),
            Lxx("G3089", "λύω", "V-AAN", "λῦσαι", 7, LemmaFormStatus.Proposed),
            Lxx("G3089", "λύω", "V-AAN", "λῦσαι", 2, LemmaFormStatus.Confirmed));

        var group = both.Groups.ShouldHaveSingleItem();
        group.LemmaKey.ShouldBe(nt.Groups.Single().LemmaKey);
        group.CountNt.ShouldBe(5);
        group.CountLxxProposed.ShouldBe(7);
        group.CountLxxConfirmed.ShouldBe(2);
        both.Forms.Select(f => (f.Corpus, f.Status, f.Occurrences)).ShouldBe([
            (LemmaFormCorpus.Lxx, LemmaFormStatus.Confirmed, 2),
            (LemmaFormCorpus.Lxx, LemmaFormStatus.Proposed, 7),
            (LemmaFormCorpus.Nt, LemmaFormStatus.Confirmed, 5)], ignoreOrder: true);
    }

    [Fact]
    public void LxxOnlyLemma_GetsItsOwnGroup_WithVariantsAndNoNtCount()
    {
        var build = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι", 5),
            Lxx("G1234B", "ἀγαθύνω", "V-PAI-1S", "ἀγαθύνω", 3, LemmaFormStatus.Proposed));

        var lxxOnly = build.Groups.Single(g => g.BaseStrongs == "G1234");
        lxxOnly.CountNt.ShouldBe(0);
        lxxOnly.CountLxxProposed.ShouldBe(3);
        lxxOnly.Variants.ShouldBe(["G1234B"]);
        lxxOnly.LemmaNoDiacritics.ShouldBe("αγαθυνω");
        build.Forms.Single(f => f.LemmaKey == lxxOnly.LemmaKey).Status.ShouldBe(LemmaFormStatus.Proposed);
    }

    [Fact]
    public void LxxWordsOfAnotherPartOfSpeech_NeverRenameTheNtGroup()
    {
        // Same base number and lemma, LXX uses it as a noun far more often than the NT uses the verb: the NT group keeps the plain key.
        var build = Build(
            new GreekWordFormSource("G3089", "λύω", "λυω", "V-AAN", "λῦσαι", 5),
            Lxx("G3089", "λύω", "N-NSF", "λύω", 500, LemmaFormStatus.Proposed));

        build.Groups.Select(g => g.LemmaKey).Order().ShouldBe(["G3089 λύω", "G3089 λύω (noun)"]);
        build.Groups.Single(g => g.PartOfSpeech == "verb").LemmaKey.ShouldBe("G3089 λύω");
    }

    [Fact]
    public void LxxWordWithUnusableCode_IsSkipped_NotGuessed()
    {
        var build = Build(Lxx("G3089", "λύω", "ZZZ-NOPE", "λῦσαι", 4, LemmaFormStatus.Proposed));

        build.Forms.ShouldBeEmpty();
        build.Groups.ShouldBeEmpty();
        build.SkippedWords.ShouldBe(4);
    }

    [Fact]
    public void StripDiacritics_RemovesAccentsBreathingsAndIotaSubscript()
    {
        GreekFormsBuilder.StripDiacritics("λύω").ShouldBe("λυω");
        GreekFormsBuilder.StripDiacritics("ᾄδω").ShouldBe("αδω");
    }
}
