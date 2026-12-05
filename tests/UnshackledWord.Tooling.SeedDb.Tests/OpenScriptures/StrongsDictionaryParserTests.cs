using UnshackledWord.Seeding.OpenScriptures;

namespace UnshackledWord.Tooling.SeedDb.Tests.OpenScriptures;

public class StrongsDictionaryParserTests
{
    // shape of strongs-greek-dictionary.js: header comment, var, unpadded keys, module.exports line (own excerpt, not dictionary text)
    private const string GreekFile = """
        /**
         *  Dictionary of Greek Words
         *  var x = { not this one };
         */

        var strongsGreekDictionary = {"G1521":{"strongs_def":" to lead in","derivation":"from G1519 (εἰς) and G71 (ἄγω);","translit":"eiságō","lemma":"εἰσάγω","kjv_def":"bring in"},
        "G2564":{"lemma":"καλέω","translit":"kaléō","derivation":"akin to the base of G2753;","strongs_def":"to call","kjv_def":"bid"},
        "G489":{"derivation":"from a compound of G473 (ἀντί) and G3408 (μισθός);","lemma":"ἀντιμισθία","translit":"antimisthía"},
        "G9999":{"derivation":"of Hebrew origin (H05467);","lemma":"Σοδόμα","translit":"Sodóma"}}; module.exports = strongsGreekDictionary;
        """;

    private const string HebrewFile = """
        /** header */
        var strongsHebrewDictionary = {"H1":{"lemma":"אָב","xlit":"ʼâb","pron":"awb","derivation":"a primitive word;","strongs_def":"father","kjv_def":"chief"},
        "H1254A":{"lemma":"בָּרָא","xlit":"bârâʼ","pron":"baw-raw'","derivation":"a primitive root;","strongs_def":"to create","kjv_def":"create"},
        "H05467":{"lemma":"סְדֹם","xlit":"Sᵉdôm","derivation":"from an unused root meaning to scorch;"}
        };
        module.exports = strongsHebrewDictionary;
        """;

    [Fact]
    public void A_Greek_entry_with_two_components_keeps_its_derivation_and_a_padded_key()
    {
        var result = StrongsDictionaryParser.Parse(GreekFile);

        var entry = result.Entries.Single(e => e.Key == "G1521");
        entry.Lemma.ShouldBe("εἰσάγω");
        entry.Translit.ShouldBe("eiságō");
        entry.Derivation.ShouldBe("from G1519 (εἰς) and G71 (ἄγω);");
        entry.StrongsDef.ShouldBe("to lead in");
        entry.KjvDef.ShouldBe("bring in");
    }

    [Fact]
    public void The_wrapper_is_stripped_and_short_keys_are_padded_to_four_digits()
    {
        var result = StrongsDictionaryParser.Parse(GreekFile);

        result.Entries.Select(e => e.Key).ShouldBe(["G1521", "G2564", "G0489", "G9999"]);
        result.Rejected.ShouldBeEmpty();
    }

    [Fact]
    public void Missing_fields_become_null()
    {
        var entry = StrongsDictionaryParser.Parse(GreekFile).Entries.Single(e => e.Key == "G0489");

        entry.StrongsDef.ShouldBeNull();
        entry.KjvDef.ShouldBeNull();
        entry.Derivation.ShouldBe("from a compound of G473 (ἀντί) and G3408 (μισθός);");
    }

    [Fact]
    public void A_Hebrew_primitive_root_reads_xlit_as_translit_and_keeps_the_letter_suffix()
    {
        var entry = StrongsDictionaryParser.Parse(HebrewFile).Entries.Single(e => e.Key == "H1254A");

        entry.Derivation.ShouldBe("a primitive root;");
        entry.Translit.ShouldBe("bârâʼ");
    }

    [Fact]
    public void A_zero_padded_Hebrew_key_loses_the_extra_zero()
    {
        var result = StrongsDictionaryParser.Parse(HebrewFile);

        result.Entries.Select(e => e.Key).ShouldBe(["H0001", "H1254A", "H5467"]);
    }

    [Fact]
    public void Of_Hebrew_origin_in_a_Greek_derivation_is_kept_verbatim_for_the_builder()
    {
        StrongsDictionaryParser.Parse(GreekFile).Entries.Single(e => e.Key == "G9999").Derivation.ShouldBe("of Hebrew origin (H05467);");
    }

    [Fact]
    public void Entries_without_lemma_bad_keys_and_duplicates_are_rejected()
    {
        const string file = """
            var d = {"G1":{"lemma":"α"},"G2":{"derivation":"x"},"X3":{"lemma":"β"},"G0001":{"lemma":"again"},"G123456":{"lemma":"γ"},"G5":"text"};
            """;

        var result = StrongsDictionaryParser.Parse(file);

        result.Entries.Select(e => e.Key).ShouldBe(["G0001"]);
        result.Rejected.ShouldBe(["G2", "X3", "G0001", "G123456", "G5"]);
    }

    [Fact]
    public void A_file_without_the_var_object_is_a_format_error()
    {
        Should.Throw<FormatException>(() => StrongsDictionaryParser.Parse("// nothing here"));
    }

    [Theory]
    [InlineData("G71", "G0071")]
    [InlineData("H05467", "H5467")]
    [InlineData("H1254a", "H1254a")]
    [InlineData("H00001", "H0001")]
    [InlineData("g1521", "G1521")]
    [InlineData("G123456", null)]
    [InlineData("1521", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeKey_follows_the_lexicon_format(string? raw, string? expected)
    {
        StrongsDictionaryParser.NormalizeKey(raw).ShouldBe(expected);
    }
}
