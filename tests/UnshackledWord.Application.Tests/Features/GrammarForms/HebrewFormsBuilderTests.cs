using System.Text;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Grammar;

namespace UnshackledWord.Application.Tests.Features.GrammarForms;

public class HebrewFormsBuilderTests
{
    internal static readonly IReadOnlyDictionary<string, HebrewLexiconEntry> Lexicon = new Dictionary<string, HebrewLexiconEntry>
    {
        ["H6965B"] = new("H6965B", "קוּם", "קום", "qum", "to arise: rise"),
        ["H6965H"] = new("H6965H", "קוּם", "קום", "qum", "to arise: raise"),
        ["H6965I"] = new("H6965I", "קוּם", "קום", "qum", "to arise: establish"),
        ["H6965A"] = new("H6965A", "קָמָי", "קמי", "qa.may", "(Leb)-kamai"),
        ["H0802G"] = new("H0802G", "אִשָּׁה", "אשה", "ish.shah", "woman"),
        ["H0559A"] = new("H0559A", "אָמַר", "אמר", "a.mar", "to say"),
        ["H6032"] = new("H6032", "עֲנָה", "ענה", "a.nah", "to answer"),
        ["H9033"] = new("H9033", "לוֹ", "לו", "lo", "to him"),
        ["H0413"] = new("H0413", "אֵל", "אל", "el", "to"),
    };

    internal static string N(string text) => text.Normalize(NormalizationForm.FormC);

    internal static GrammarFormsBuild Build(params HebrewWordFormSource[] sources) => HebrewFormsBuilder.Build(sources, Lexicon);

    [Fact]
    public void RootSegment_DropsThePrefix_AndTheCantillation()
    {
        var build = Build(new HebrewWordFormSource("H9001/{H6965B}", "Hc/Vqw3ms", "וַ/יָּ֣קָם", 7), new HebrewWordFormSource("H9001/{H6965B}", "Hc/Vqw3ms", "וַ/יָּ֙קָם֙", 3));

        var form = build.Forms.ShouldHaveSingleItem();
        form.Form.ShouldBe(N("יָּקָם"));
        form.FormKey.ShouldBe(N("יָּקָם"));
        form.Form.ShouldNotStartWith("וַ");
        form.Code.ShouldBe("Vqw3ms");
        form.Corpus.ShouldBe(LemmaFormCorpus.Ot);
        form.Status.ShouldBe(LemmaFormStatus.Confirmed);
        form.Occurrences.ShouldBe(10);
        form.Suffix.ShouldBeNull();
        form.ParadigmGroup.ShouldBe(ParadigmGroup.Finite);
        form.Keys.Stem.ShouldBe(MorphologyKey.Qal);
        form.Keys.HebrewForm.ShouldBe(MorphologyKey.SequentialImperfect);
        build.SkippedWords.ShouldBe(0);
    }

    [Fact]
    public void VerseEndSignAndParagraphMarker_AreNotPartOfTheForm()
    {
        var build = Build(new HebrewWordFormSource("{H6965B}", "HVqi3ms", "יָק֖וּם\\׃\\ \\פ", 1));

        build.Forms.ShouldHaveSingleItem().Form.ShouldBe(N("יָקוּם"));
    }

    [Fact]
    public void WordWithoutPrefix_KeepsItsForm()
    {
        var build = Build(new HebrewWordFormSource("{H6965B}", "HVqv2fs", "ק֚וּמִי", 2));

        build.Forms.ShouldHaveSingleItem().Form.ShouldBe(N("קוּמִי"));
    }

    [Fact]
    public void SuffixedNoun_KeepsTheSuffixInTheFormAndAsKey()
    {
        var build = Build(new HebrewWordFormSource("{H0802G}/H9023", "HNcfsc/Sp3ms", "אִשְׁתּ/וֹ\\׃", 4));

        var form = build.Forms.ShouldHaveSingleItem();
        form.Form.ShouldBe(N("אִשְׁתּוֹ"));
        form.Suffix.ShouldBe("3ms");
        form.Code.ShouldBe("Ncfsc");
        form.Keys.State.ShouldBe(MorphologyKey.Construct);
        form.ParadigmGroup.ShouldBe(ParadigmGroup.Nominal);
        build.Groups.ShouldHaveSingleItem().LemmaKey.ShouldBe("H0802 אִשָּׁה");
    }

    [Fact]
    public void AramaicStem_GetsLanguageArc()
    {
        var build = Build(new HebrewWordFormSource("{H6032}", "AVqrmsa", "עָנֵ֤ה", 10));

        var group = build.Groups.ShouldHaveSingleItem();
        group.Language.ShouldBe(LemmaLanguage.Aramaic);
        group.CountOt.ShouldBe(10);
        group.CountNt.ShouldBe(0);
        var form = build.Forms.ShouldHaveSingleItem();
        form.Keys.Stem.ShouldBe(MorphologyKey.Qal);
        form.Keys.HebrewForm.ShouldBe(MorphologyKey.ParticipleActive);
        form.ParadigmGroup.ShouldBe(ParadigmGroup.Participle);
        form.Form.ShouldBe(N("עָנֵה"));
    }

    [Fact]
    public void MeaningVariants_FormOneGroup_AndTheOtherLemmaStaysApart()
    {
        var build = Build(
            new HebrewWordFormSource("H9001/{H6965B}", "Hc/Vqw3ms", "וַ/יָּ֣קָם", 100),
            new HebrewWordFormSource("{H6965I}", "HVhp3ms", "הֵקִים", 40),
            new HebrewWordFormSource("{H6965H}", "HVhp3ms", "הֵקִים", 5),
            new HebrewWordFormSource("{H6965A}", "HNpm", "קָמָי", 1));

        build.Groups.Select(g => g.LemmaKey).Order(StringComparer.Ordinal).ShouldBe(["H6965 קוּם", "H6965 קָמָי"], ignoreOrder: true);
        var verb = build.Groups.Single(g => g.LemmaKey == "H6965 קוּם");
        verb.Language.ShouldBe(LemmaLanguage.Hebrew);
        verb.Variants.ShouldBe(["H6965B", "H6965H", "H6965I"]);
        verb.CountOt.ShouldBe(145);
        verb.PartOfSpeech.ShouldBe(MorphologyKey.Verb);
        verb.Transliteration.ShouldBe("qum");
        build.Groups.Single(g => g.LemmaKey == "H6965 קָמָי").PartOfSpeech.ShouldBe(MorphologyKey.NounProper);
        build.Forms.Count(f => f.LemmaKey == "H6965 קוּם").ShouldBe(3);
        build.Forms.Single(f => f.Strongs == "H6965I").Occurrences.ShouldBe(40);
    }

    [Fact]
    public void WordsThatCannotBeReducedWithoutGuessing_AreSkippedAndCounted()
    {
        var build = Build(
            new HebrewWordFormSource("H9001/{H6965B}", "Hc/Vqw3ms", "וַיָּקָם", 2),                  // segment count differs
            new HebrewWordFormSource("H9005/{H9033}", "HRd/Sp3ms", "ל/וֹ", 4),                         // STEP's root is the suffix pronoun, the decoder's the preposition
            new HebrewWordFormSource("{H0802G}/H9011", "HNcfsa/Sd", "אִשָּׁ/ה", 3),                    // directional he is no pronominal suffix
            new HebrewWordFormSource("{H1234X}", "HVqp3ms", "אבג", 5),                                  // no lexicon entry
            new HebrewWordFormSource("{H6965B}", "HVqp", "קָם", 6));                                    // finite verb without person

        build.Forms.ShouldBeEmpty();
        build.Groups.ShouldBeEmpty();
        build.SkippedWords.ShouldBe(20);
        build.SkipReasons!["segmentMismatch"].ShouldBe(2);
        build.SkipReasons["rootMismatch"].ShouldBe(4);
        build.SkipReasons["suffix"].ShouldBe(3);
        build.SkipReasons["lexicon"].ShouldBe(5);
        build.SkipReasons["code"].ShouldBe(6);
        build.SkippedCodes.ShouldBe(["Vqp"]);
    }

    [Fact]
    public void SameFormWithTwoSuffixes_BecomesTwoRows()
    {
        var build = Build(
            new HebrewWordFormSource("{H0802G}/H9023", "HNcfsc/Sp3ms", "אִשְׁתּ/וֹ", 4),
            new HebrewWordFormSource("{H0802G}/H9034", "HNcfsc/Sp3fs", "אִשְׁתּ/וֹ", 2),
            new HebrewWordFormSource("{H0802G}", "HNcfsa", "אִשָּׁה", 9));

        build.Forms.Count.ShouldBe(3);
        build.Forms.Where(f => f.Code == "Ncfsc").Select(f => (f.Suffix, f.Occurrences)).ShouldBe([("3fs", 2), ("3ms", 4)]);
        build.SkippedWords.ShouldBe(0);
        build.Groups.ShouldHaveSingleItem().CountOt.ShouldBe(15);
    }

    [Fact]
    public void Pronoun_IsListedAsSingleForm()
    {
        var build = Build(new HebrewWordFormSource("{H0413}", "HPp3ms", "אֵלָ֔יו", 1));

        build.Forms.ShouldHaveSingleItem().ParadigmGroup.ShouldBe(ParadigmGroup.Indeclinable);
    }
}
