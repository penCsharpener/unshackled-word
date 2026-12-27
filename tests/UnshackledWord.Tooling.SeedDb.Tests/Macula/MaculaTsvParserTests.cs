using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Tests.Macula;

public class MaculaTsvParserTests
{
    private const string GreekTsv =
        "xml:id\tref\trole\tclass\ttype\tenglish\tmandarin\tgloss\ttext\tafter\tlemma\tnormalized\tstrong\tmorph\tperson\tnumber\tgender\tcase\ttense\tvoice\tmood\tdegree\tdomain\tln\tframe\tsubjref\treferent\n"
        + "n40001001001\tMAT 1:1!1\t\tnoun\tcommon\t\t\t[The] book\tΒίβλος\t \tβίβλος\tΒίβλος\t976\tN-NSF\t\tsingular\tfeminine\tnominative\t\t\t\t\t033005\t33.38\t\t\t\n"
        + "n43003016013\tJHN 3:16!13\ts\tpron\t\t\t\twho\tὃς\t \tὅς\tὃς\t3739\tR-NSM\t\t\t\t\t\t\t\t\t\t\t\tn43003016003;n43003016004\tn43001001003\n";

    private const string HebrewTsv =
        "xml:id\tref\tclass\ttext\ttransliteration\tafter\tstrongnumberx\tstronglemma\tsensenumber\tgreek\tgreekstrong\tgloss\tenglish\tmandarin\tstem\tmorph\tlang\tlemma\tpos\tperson\tgender\tnumber\tstate\ttype\tlexdomain\tcontextualdomain\tcoredomain\tsdbh\textends\tframe\tsubjref\tparticipantref\n"
        + "o010010110131\tGEN 1:11!13\tprep\tלְ\tlə\t\t3807a\tלְ\t\t\t\tto\tto\t\t\tR\tH\tלְ\tpreposition\t\t\t\t\t\t\t\t\t\t\t\t\t\n"
        + "o010010110133\tGEN 1:11!13\tpron\tוֹ\t\t \t2050c\tהוּא\t\t\t\tits\ttheir\t\t\tSp3ms\tH\tהוּא\tpronoun\t\t\t\t\t\t\t\t\t\t\t\t\t010010110091\n"
        + "o010010050031ה\tGEN 1:5!3\tnoun\tיֹום\tyôm\t \t3117\tיֹום\t\t\t\tday\tday\t\t\tNcmsa\tH\tיֹום\tnoun\t\t\t\t\t\t\t\t\t\t\t\t010010050021 010010050022\t\n";

    [Fact]
    public void Greek_rows_become_words_with_normalized_ids()
    {
        var tokens = MaculaTsvParser.ParseGreek(new StringReader(GreekTsv)).ToList();

        tokens.Count.ShouldBe(2);
        var first = tokens[0];
        first.Id.ShouldBe("n40001001001");
        (first.BibleBookId, first.Chapter, first.Verse, first.WordNo).ShouldBe((40, 1, 1, 1));
        first.MorphemeNo.ShouldBeNull();
        first.Text.ShouldBe("Βίβλος");
        first.Class.ShouldBe("noun");
        first.ReferentIds.ShouldBeEmpty();
        first.SubjectRefIds.ShouldBeEmpty();

        var relative = tokens[1];
        (relative.BibleBookId, relative.Chapter, relative.Verse, relative.WordNo).ShouldBe((43, 3, 16, 13));
        relative.SubjectRefIds.ShouldBe(["n43003016003", "n43003016004"]);
        relative.ReferentIds.ShouldBe(["n43001001003"]);
    }

    [Fact]
    public void Hebrew_rows_become_morphemes_and_referents_regain_the_o_prefix()
    {
        var tokens = MaculaTsvParser.ParseHebrew(new StringReader(HebrewTsv)).ToList();

        tokens.Count.ShouldBe(3);
        tokens[0].MorphemeNo.ShouldBe(1);
        tokens[0].WordNo.ShouldBe(13);
        tokens[0].ReferentIds.ShouldBeEmpty();

        var suffix = tokens[1];
        suffix.Id.ShouldBe("o010010110133");
        (suffix.BibleBookId, suffix.Chapter, suffix.Verse, suffix.WordNo, suffix.MorphemeNo).ShouldBe((1, 1, 11, 13, 3));
        suffix.Text.ShouldBe("וֹ");
        suffix.ReferentIds.ShouldBe(["o010010110091"]);

        // an id with a trailing letter keeps it; the morpheme is still the digit after the word number
        var trailing = tokens[2];
        trailing.Id.ShouldBe("o010010050031ה");
        trailing.MorphemeNo.ShouldBe(1);
        trailing.SubjectRefIds.ShouldBe(["o010010050021", "o010010050022"]);
    }

    [Fact]
    public void Hebrew_rows_carry_the_greek_equivalent_and_the_gloss()
    {
        const string tsv = "xml:id\tref\tclass\ttext\tsubjref\tparticipantref\tgreek\tgreekstrong\tgloss\n"
                           + "o010010010012\tGEN 1:1!1\tnoun\tרֵאשִׁית\t\t\tἀρξῇ\t746\tbeginning\n";

        var token = MaculaTsvParser.ParseHebrew(new StringReader(tsv)).Single();

        (token.Greek, token.GreekStrongs, token.Gloss).ShouldBe(("ἀρξῇ", "746", "beginning"));
    }

    [Fact]
    public void A_bad_ref_names_its_line()
    {
        const string bad = "xml:id\tref\tclass\ttext\tsubjref\treferent\nn1\tXXX 1:1!1\tnoun\ta\t\t\n";

        var exception = Should.Throw<FormatException>(() => MaculaTsvParser.ParseGreek(new StringReader(bad)).ToList());
        exception.Message.ShouldContain("line 2");
    }

    [Fact]
    public void A_missing_column_is_reported()
    {
        Should.Throw<FormatException>(() => MaculaTsvParser.ParseGreek(new StringReader("xml:id\tref\n")).ToList())
            .Message.ShouldContain("class");
    }

    [Theory]
    [InlineData("GEN 1:11!13", 1, 1, 11, 13)]
    [InlineData("REV 22:21!5", 66, 22, 21, 5)]
    [InlineData("1SA 3:4!1", 9, 3, 4, 1)]
    [InlineData("SNG 1:1!2", 22, 1, 1, 2)]
    public void Refs_are_parsed(string value, int book, int chapter, int verse, int word)
    {
        MaculaTsvParser.TryParseRef(value, out var b, out var c, out var v, out var w).ShouldBeTrue();
        (b, c, v, w).ShouldBe((book, chapter, verse, word));
    }
}
