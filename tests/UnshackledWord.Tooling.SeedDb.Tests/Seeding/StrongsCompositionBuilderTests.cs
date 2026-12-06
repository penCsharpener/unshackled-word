using System.Text.Json;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Seeding.Derived;
using UnshackledWord.Seeding.OpenScriptures;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

public class StrongsCompositionBuilderTests
{
    private static CompositionLexiconRow Row(string key, string word, string? lexicon = null, string? extra = null)
    {
        var language = key[0] == 'G' ? 2 : 0;
        var number = int.Parse(new string(key.Skip(1).TakeWhile(char.IsDigit).ToArray()));

        return new CompositionLexiconRow(number, key, language, number, extra, word, word, null, lexicon);
    }

    private static StrongsDictionaryEntry Entry(string key, string lemma, string? derivation) => new(key, lemma, null, derivation, null, null);

    private static StrongsCompositionResult Build(CompositionLexiconRow[] rows, params StrongsDictionaryEntry[] dictionary) => StrongsCompositionBuilder.Build(rows, dictionary);

    private static CompositionLexiconRow[] Greek() =>
    [
        Row("G1519", "εἰς"), Row("G0071", "ἄγω"), Row("G1521", "εἰσάγω"), Row("G5056", "τέλος"), Row("G5055", "τελέω"),
        Row("G0001G", "α, Ἀλφα", extra: "G"), Row("G0001H", "ἆ", extra: "H"), Row("G0561", "ἄπειρος"), Row("G0005", "ἀγαπάω"),
    ];

    private static string Shape(StrongsCompositionResult result, string parent) =>
        string.Join("|", result.Links.Where(l => l.ParentKey == parent).OrderBy(l => l.Position).Select(l => $"{l.Kind}{(l.Hedged ? "?" : "")}:{l.ComponentKey ?? $"form({l.ComponentForm})"}"));

    // ---- phrase rules ----

    [Fact]
    public void A_preposition_and_a_word_become_prefix_and_stem_in_reading_order()
    {
        var result = Build(Greek(), Entry("G1521", "εἰσάγω", "from G1519 (εἰς) and G71 (ἄγω);"));

        Shape(result, "G1521").ShouldBe("prefix:G1519|stem:G0071");
        result.Links.Select(l => l.Position).ShouldBe([1, 2]);
        result.Links.ShouldAllBe(l => l.Source == StrongsComposition.SourceTextParse && l.Status == StrongsComposition.Confirmed);
        result.Checks.ShouldBe([new CompositionCheckResult("G1521", StrongsComposition.Links, StrongsCompositionBuilder.OriginDictionary)]);
    }

    [Fact]
    public void Two_words_that_are_not_prepositions_are_compound_parts()
    {
        var rows = new[] { Row("G1199", "δεσμός"), Row("G5441", "φυλακτήριος"), Row("G1200", "δεσμοφύλαξ") };

        Shape(Build(rows, Entry("G1200", "δεσμοφύλαξ", "from G1199 (δεσμός) and G5441 (φυλακτήριος);")), "G1200").ShouldBe("compoundPart:G1199|compoundPart:G5441");
    }

    [Fact]
    public void A_single_number_is_derivedFrom_and_zero_padded_numbers_are_read()
    {
        var rows = new[] { Row("G5056", "τέλος"), Row("G5055", "τελέω") };

        Shape(Build(rows, Entry("G5055", "τελέω", "from G05056 (τέλος);")), "G5055").ShouldBe("derivedFrom:G5056");
    }

    [Theory]
    [InlineData("by reduplication from G5056 (τέλος);")]
    [InlineData("neuter of G5056 (τέλος);")]
    [InlineData("feminine of G5056 (τέλος);")]
    [InlineData("adverb from G5056 (τέλος);")]
    [InlineData("from a derivative of G5056 (τέλος);")]
    public void Relation_words_in_front_of_one_number_are_derivedFrom(string derivation)
    {
        Shape(Build([Row("G5056", "τέλος"), Row("G5055", "τελέω")], Entry("G5055", "τελέω", derivation)), "G5055").ShouldBe("derivedFrom:G5056");
    }

    [Fact]
    public void Neuter_of_a_compound_of_two_numbers_gives_two_compound_parts()
    {
        var rows = new[] { Row("G5056", "τέλος"), Row("G0005", "ἀγαπάω"), Row("G5055", "τελέω") };

        Shape(Build(rows, Entry("G5055", "τελέω", "neuter of a compound of G5056 (τέλος) and G5 (ἀγαπάω);")), "G5055").ShouldBe("compoundPart:G5056|compoundPart:G0005");
    }

    [Theory]
    [InlineData("probably from")]
    [InlineData("perhaps from")]
    [InlineData("apparently from")]
    public void Hedge_words_set_the_hedged_flag(string phrase)
    {
        var result = Build([Row("G5056", "τέλος"), Row("G5055", "τελέω")], Entry("G5055", "τελέω", $"{phrase} G5056 (τέλος);"));

        Shape(result, "G5055").ShouldBe("derivedFrom?:G5056");
    }

    [Fact]
    public void A_variation_of_is_variantOf()
    {
        Shape(Build([Row("H0209", "אוֹנָן"), Row("H0208", "אוֹן")], Entry("H0208", "אוֹן", "a variation of H209 (אוֹנָן); strong;")), "H0208").ShouldBe("variantOf:H0209");
    }

    [Theory]
    [InlineData("a primitive root;", StrongsComposition.Primitive)]
    [InlineData("a primary verb;", StrongsComposition.Primitive)]
    [InlineData("apparently a primary word;", StrongsComposition.Primitive)]
    [InlineData("of foreign origin;", StrongsComposition.Foreign)]
    [InlineData("of Latin origin;", StrongsComposition.Foreign)]
    [InlineData("of foreign origin (compare H04074);", StrongsComposition.Foreign)]
    [InlineData("of Hebrew origin;", StrongsComposition.Foreign)]
    public void Primitive_and_foreign_phrases_write_a_check_and_no_links(string derivation, string outcome)
    {
        var result = Build([Row("G5055", "τελέω")], Entry("G5055", "τελέω", derivation));

        result.Links.ShouldBeEmpty();
        result.Checks.ShouldBe([new CompositionCheckResult("G5055", outcome, StrongsCompositionBuilder.OriginDictionary)]);
    }

    [Fact]
    public void Of_Hebrew_origin_with_a_number_is_borrowedFrom_and_feeds_a_pair()
    {
        var result = Build([Row("G4670", "Σόδομα"), Row("H5467", "סְדֹם")], Entry("G4670", "Σόδομα", "of Hebrew origin (H05467);"));

        Shape(result, "G4670").ShouldBe("borrowedFrom:H5467");
        result.Pairs.ShouldBe([new CompositionLanguagePair("G4670", "H5467")]);
        result.Checks.Single().Outcome.ShouldBe(StrongsComposition.Links);
    }

    [Fact]
    public void A_Hebrew_entry_of_Greek_origin_makes_the_pair_with_the_Greek_key_first()
    {
        var result = Build([Row("H1234", "x"), Row("G0100", "y")], Entry("H1234", "x", "of Greek origin (G100);"));

        result.Pairs.ShouldBe([new CompositionLanguagePair("G0100", "H1234")]);
    }

    [Fact]
    public void Uncertain_and_unused_root_and_text_without_numbers_write_nothing()
    {
        var result = Build([Row("G5055", "τελέω")], Entry("G5055", "τελέω", "of uncertain affinity;"));
        result.Links.ShouldBeEmpty();
        result.Checks.ShouldBeEmpty();

        Build([Row("H0100", "x")], Entry("H0100", "x", "from an unused root (apparently meaning to turn);")).Links.ShouldBeEmpty();
        Build([Row("G5055", "τελέω")], Entry("G5055", "τελέω", "from (a straight reed, i.e. rod);")).Checks.ShouldBeEmpty();
    }

    [Fact]
    public void A_part_without_a_number_makes_the_entry_partial_and_nothing_is_written()
    {
        var result = Build([Row("G4067", "x"), Row("G4012", "περί")], Entry("G4067", "x", "from a comparative of G4012 (περί) and (to rub);"));

        result.Links.ShouldBeEmpty();
        result.Report.SkippedByReason[StrongsCompositionBuilder.ReasonPartial].ShouldBe(1);
    }

    [Fact]
    public void Akin_to_is_not_a_derivation()
    {
        var result = Build([Row("G5055", "τελέω"), Row("G5056", "τέλος")], Entry("G5055", "τελέω", "probably akin to G5056 (τέλος);"));

        result.Links.ShouldBeEmpty();
        result.Report.SkippedByReason[StrongsCompositionBuilder.ReasonUnparsed].ShouldBe(1);
    }

    [Fact]
    public void The_negative_particle_G1_becomes_the_form_a_privative_whatever_its_two_rows()
    {
        var result = Build(Greek(), Entry("G0561", "ἄπειρος", "from G1 (Α) (as a negative particle) and G5056 (τέλος);"));

        Shape(result, "G0561").ShouldBe("prefix:form(ἀ-)|stem:G5056");
    }

    [Fact]
    public void From_the_same_as_copies_the_components_of_the_target_and_is_open_when_there_are_none()
    {
        var rows = new[] { Row("G1519", "εἰς"), Row("G0071", "ἄγω"), Row("G1521", "εἰσάγω"), Row("G2276", "ἧσσον"), Row("G2274", "ἧττον"), Row("G9999", "z") };
        var result = Build(
            rows,
            Entry("G1521", "εἰσάγω", "from G1519 (εἰς) and G71 (ἄγω);"),
            Entry("G2274", "ἧττον", "from the same as G1521 (εἰσάγω);"),
            Entry("G2276", "ἧσσον", "from the same as G9999 (z);"));

        Shape(result, "G2274").ShouldBe("prefix:G1519|stem:G0071");
        result.Links.ShouldNotContain(l => l.ParentKey == "G2276");
        result.Report.SkippedByReason[StrongsCompositionBuilder.ReasonOpen].ShouldBe(1);
    }

    [Fact]
    public void A_link_to_the_entry_itself_is_never_written()
    {
        var result = Build([Row("G5055", "τελέω")], Entry("G5055", "τελέω", "from G5055 (τελέω);"));

        result.Links.ShouldBeEmpty();
    }

    // ---- number to STEP key ----

    [Fact]
    public void Step_1_one_row_of_the_number_is_the_key()
    {
        Shape(Build([Row("G5056", "τέλος"), Row("G5055", "τελέω")], Entry("G5055", "τελέω", "from G5056 (τέλος);")), "G5055").ShouldBe("derivedFrom:G5056");
    }

    [Fact]
    public void Step_2_the_spelling_in_the_parentheses_picks_one_of_several_rows()
    {
        var rows = new[] { Row("G2000A", "ἀλφα", extra: "A"), Row("G2000B", "βῆτα", extra: "B"), Row("G5055", "τελέω") };

        Shape(Build(rows, Entry("G5055", "τελέω", "from G2000 (βῆτα);")), "G5055").ShouldBe("derivedFrom:G2000B");
    }

    [Fact]
    public void Step_3_the_one_row_without_Extra_wins_when_the_spelling_does_not_decide()
    {
        var rows = new[] { Row("G2000", "ἄλφα"), Row("G2000B", "βῆτα", extra: "B"), Row("G5055", "τελέω") };

        Shape(Build(rows, Entry("G5055", "τελέω", "from G2000 (γάμμα);")), "G5055").ShouldBe("derivedFrom:G2000");
    }

    [Fact]
    public void Step_4_a_parent_with_rows_of_the_same_spelling_gets_the_derivation_for_every_row()
    {
        var rows = new[] { Row("H1254A", "בָּרָא", extra: "A"), Row("H1254B", "בָּרָא", extra: "B"), Row("H0100", "אָב") };
        var result = Build(rows, Entry("H1254", "בָּרָא", "from H100 (אָב);"));

        Shape(result, "H1254A").ShouldBe("derivedFrom:H0100");
        Shape(result, "H1254B").ShouldBe("derivedFrom:H0100");
        result.Checks.Select(c => c.Key).ShouldBe(["H1254A", "H1254B"]);
    }

    [Fact]
    public void Step_5_an_ambiguous_component_is_skipped_and_counted_never_guessed()
    {
        var rows = new[] { Row("G3624G", "οἶκος", extra: "G"), Row("G3624H", "οἶκος", extra: "H"), Row("G3832", "x") };
        var result = Build(rows, Entry("G3832", "x", "from G3624 (οἶκος);"));

        result.Links.ShouldBeEmpty();
        result.Report.Ambiguous.ShouldBe(1);
        result.Report.Skipped.Single().Detail.ShouldContain("G3624G,G3624H");
    }

    [Fact]
    public void A_parent_with_several_spellings_is_ambiguous_a_number_without_row_is_unmapped()
    {
        var rows = new[] { Row("H0500A", "אַחַת", extra: "A"), Row("H0500B", "אחד", extra: "B"), Row("H0100", "אָב") };
        var result = Build(rows, Entry("H0500", "אחז", "from H100 (אָב);"), Entry("H0100", "אָב", "from H777 (x);"));

        result.Links.ShouldBeEmpty();
        result.Report.Ambiguous.ShouldBe(1);
        result.Report.Unmapped.ShouldBe(1);
    }

    // ---- Abbott-Smith ----

    private static string Paren(string head, string segment) => $"<b>{head}</b>, -ου<BR />{segment}<BR /><b>gloss</b>";

    [Fact]
    public void A_parenthesised_segment_with_one_Greek_word_is_derivedFrom()
    {
        var rows = new[] { Row("G0100", "ἀδάπανος", Paren("ἀδάπανος", " (δαπάνη) ")), Row("G1160", "δαπάνη") };
        var result = Build(rows);

        Shape(result, "G0100").ShouldBe("derivedFrom:G1160");
        result.Links.Single().Origin.ShouldBe(StrongsCompositionBuilder.OriginAbbottParen);
    }

    [Fact]
    public void Several_Greek_words_are_compound_parts_and_a_leading_preposition_a_prefix_and_a_gloss_ends_the_derivation()
    {
        var rows = new[]
        {
            Row("G2184", "ἐφήμερος", Paren("ἐφ-ήμερος", "(ἐπί, ἡμέρα, for a day)")), Row("G1909", "ἐπί"), Row("G2250", "ἡμέρα"),
            Row("G3716", "ὀρθοποδέω", Paren("ὀρθοποδέω", "(ὀρθός, ποῦς, going straight)")), Row("G3717", "ὀρθός"), Row("G4228", "πούς"),
        };
        var result = Build(rows);

        Shape(result, "G2184").ShouldBe("prefix:G1909|stem:G2250");
        Shape(result, "G3716").ShouldBe("compoundPart:G3717|compoundPart:G4228");
    }

    [Fact]
    public void An_unresolvable_or_homograph_word_skips_the_whole_segment()
    {
        var rows = new[]
        {
            Row("G0100", "a", Paren("a", "(ῥίπτω)")),
            Row("G0200", "b", Paren("b", "(οἶκος)")), Row("G0201", "οἶκος"), Row("G0202", "οἶκος"),
            Row("G0300", "c", "<b>c</b><BR />(Heb. סדם)<BR />"),
        };
        var result = Build(rows);

        result.Links.ShouldBeEmpty();
        result.Report.Unmapped.ShouldBe(1);
        result.Report.Ambiguous.ShouldBe(1);
    }

    [Fact]
    public void A_hyphen_head_is_prefix_and_stem_and_form_only_prefixes_are_kept_as_forms()
    {
        var rows = new[]
        {
            Row("G1521", "εἰσάγω", "<b>εἰσ-άγω</b><BR />to lead in"), Row("G1519", "εἰς"), Row("G0071", "ἄγω"),
            Row("G2174", "εὐψυχέω", "<b>εὐ-ψυχέω</b><BR />to be of good cheer"), Row("G2095", "εὖ"), Row("G5590", "ψυχέω"),
            Row("G0300", "ἀμαθής", "<b>ἀ-μαθής</b><BR />ignorant"), Row("G3129", "μαθής"),
        };
        var result = Build(rows);

        Shape(result, "G1521").ShouldBe("prefix:G1519|stem:G0071");
        Shape(result, "G2174").ShouldBe("prefix:G2095|stem:G5590");
        Shape(result, "G0300").ShouldBe("prefix:form(ἀ-)|stem:G3129");
        result.Links.ShouldAllBe(l => l.Origin == StrongsCompositionBuilder.OriginAbbottHyphen);
    }

    [Fact]
    public void An_an_prefix_is_ambiguous_between_privative_and_ana_and_skipped()
    {
        var rows = new[] { Row("G0301", "ἀνάξιος", "<b>ἀν-άξιος</b><BR />unworthy"), Row("G0302", "ἄξιος") };
        var result = Build(rows);

        result.Links.ShouldBeEmpty();
        result.Report.Ambiguous.ShouldBe(1);
    }

    [Fact]
    public void Abbott_Smith_only_fills_entries_without_a_dictionary_result_and_a_difference_is_listed()
    {
        var rows = new[]
        {
            Row("G1521", "εἰσάγω", "<b>εἰσ-άγω</b><BR />(ἀγω)<BR />"), Row("G1519", "εἰς"), Row("G0071", "ἄγω"), Row("G0072", "ἀγω"),
        };
        var result = Build(rows, Entry("G1521", "εἰσάγω", "from G1519 (εἰς) and G71 (ἄγω);"));

        Shape(result, "G1521").ShouldBe("prefix:G1519|stem:G0071");
        result.Report.Disagreements.Count.ShouldBeLessThanOrEqualTo(1);
        result.Links.ShouldAllBe(l => l.Origin == StrongsCompositionBuilder.OriginDictionary);
    }

    // ---- report ----

    [Fact]
    public void The_report_counts_phrases_origins_kinds_and_outcomes()
    {
        var result = Build(
            Greek(),
            Entry("G1521", "εἰσάγω", "from G1519 (εἰς) and G71 (ἄγω);"),
            Entry("G5055", "τελέω", "from G5056 (τέλος);"),
            Entry("G0005", "ἀγαπάω", "a primary verb;"));

        result.Report.PhraseCounts["from [compound]"].ShouldBe(1);
        result.Report.PhraseCounts["from"].ShouldBe(1);
        result.Report.PhraseCounts["primitive"].ShouldBe(1);
        result.Report.LinksByKind[StrongsComposition.KindPrefix].ShouldBe(1);
        result.Report.LinksByKind[StrongsComposition.KindDerivedFrom].ShouldBe(1);
        result.Report.ChecksByOutcome[StrongsComposition.Links].ShouldBe(2);
        result.Report.ChecksByOutcome[StrongsComposition.Primitive].ShouldBe(1);
        result.Report.KeysByOrigin[StrongsCompositionBuilder.OriginDictionary].ShouldBe(3);
    }

    // ---- golden pairs ----

    private static IEnumerable<(string Parent, string Expected)> GoldenRows()
    {
        using var stream = typeof(StrongsCompositionBuilderTests).Assembly.GetManifestResourceStream("composition-golden-pairs.csv")!;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var comma = line.IndexOf(',');

            yield return (line[..comma], line[(comma + 1)..]);
        }
    }

    [Fact]
    public void The_golden_file_holds_only_valid_keys()
    {
        var rows = GoldenRows().ToList();

        rows.Count.ShouldBeGreaterThanOrEqualTo(40);
        foreach (var (parent, expected) in rows)
        {
            StrongsComposition.IsValidKey(parent).ShouldBeTrue(parent);
            foreach (var part in expected.Split('|').Where(p => !p.StartsWith("outcome:", StringComparison.Ordinal) && !p.Contains("form(", StringComparison.Ordinal)))
            {
                StrongsComposition.IsValidKey(part[(part.IndexOf(':') + 1)..]).ShouldBeTrue($"{parent} {part}");
            }
        }
    }

    /// <summary>
    /// Runs the builder on the real data (set <c>UNSHACKLEDWORD_COMPOSITION_GOLDEN_DIR</c> to a folder with <c>lexicon.json</c> = the JSON export of
    /// <c>StepStrongsLexicon</c> from the dev DB, <c>greek.js</c> and <c>hebrew.js</c> = the pinned Open Scriptures files) and compares every golden row.
    /// </summary>
    [Fact]
    public void The_golden_pairs_hold_on_the_real_lexicon_and_dictionaries()
    {
        var directory = Environment.GetEnvironmentVariable("UNSHACKLEDWORD_COMPOSITION_GOLDEN_DIR");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "UNSHACKLEDWORD_COMPOSITION_GOLDEN_DIR is not set.");

        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!, "lexicon.json")));
        string? Text(JsonElement e, string name) => e.GetProperty(name).ValueKind == JsonValueKind.Null ? null : e.GetProperty(name).GetString();
        var rows = document.RootElement.EnumerateArray()
            .Select(e => new CompositionLexiconRow(e.GetProperty("Id").GetInt32(), Text(e, "StrongsKey")!, e.GetProperty("LanguageId").GetInt32(), e.GetProperty("Number").GetInt32(), Text(e, "Extra"), Text(e, "OriginalWord") ?? string.Empty, Text(e, "OriginalWordNoDiacritics") ?? string.Empty, Text(e, "Gloss"), Text(e, "Lexicon")))
            .ToList();
        var dictionary = StrongsDictionaryParser.Parse(File.ReadAllText(Path.Combine(directory!, "greek.js"))).Entries
            .Concat(StrongsDictionaryParser.Parse(File.ReadAllText(Path.Combine(directory!, "hebrew.js"))).Entries)
            .ToList();
        var result = StrongsCompositionBuilder.Build(rows, dictionary);

        foreach (var (parent, expected) in GoldenRows())
        {
            var actual = expected.StartsWith("outcome:", StringComparison.Ordinal)
                ? "outcome:" + result.Checks.Single(c => c.Key == parent).Outcome
                : Shape(result, parent);

            actual.ShouldBe(expected, parent);
        }
    }
}
