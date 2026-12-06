using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Sync;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Tests.Features.Composition;

/// <summary>Roadmap 0034.11: the pure translation of a confirmed composition set into the vocab root shape and the compare table against the existing vocab root.</summary>
public class CompositionVocabWriteBackTests
{
    private static readonly Dictionary<string, int> Lexicon = new()
    {
        ["G1537"] = CompositionLanguage.Greek,   // ἐκ
        ["G1909"] = CompositionLanguage.Greek,   // ἐπί
        ["G4198"] = CompositionLanguage.Greek,   // πορεύομαι
        ["G1607"] = CompositionLanguage.Greek,   // ἐκπορεύομαι
        ["G1342"] = CompositionLanguage.Greek,   // δίκαιος
        ["G0094"] = CompositionLanguage.Greek,   // ἄδικος
        ["G1"] = CompositionLanguage.Greek,
        ["G2095"] = CompositionLanguage.Greek,   // εὐ-
        ["G0001"] = CompositionLanguage.Greek,   // ἀ- is only a form
        ["H1254A"] = CompositionLanguage.Hebrew, // בָּרָא (verb)
        ["H1255"] = CompositionLanguage.Hebrew,  // a noun
        ["H1300"] = CompositionLanguage.Hebrew,  // a verb
        ["H1301"] = CompositionLanguage.Hebrew,
        ["A0001"] = CompositionLanguage.Aramaic, // Aramaic word
        ["A0002"] = CompositionLanguage.Aramaic, // Aramaic verb
    };

    private static readonly Dictionary<string, string> Verbs = new()
    {
        ["H1254A"] = "ברא",
        ["H1300"] = "דבר",
        ["H1301"] = "דגל",
        ["A0002"] = "כתב",
    };

    private static int? LanguageOf(string key) => Lexicon.TryGetValue(key, out var language) ? language : null;

    private static string? VerbOf(string key) => Verbs.GetValueOrDefault(key);

    private static CompositionPlanPart Part(int position, string? key, string kind, string? form = null, bool hedged = false) => new(position, key, form, kind, hedged);

    private static CompositionWriteBackSet Links(string key, string source, params CompositionPlanPart[] parts) => new(key, source, StrongsComposition.Links, parts);

    private static CompositionWriteBackSet Primitive(string key, string source = StrongsComposition.SourceHuman) => new(key, source, StrongsComposition.Primitive, []);

    private static CompositionVocabTranslation Translate(CompositionWriteBackSet set) => CompositionVocabTranslator.Translate(set, LanguageOf, VerbOf);

    // ---- translate --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Greek_prefix_and_stem_become_prefix_keys_and_root_key()
    {
        var shape = Translate(Links("G1607", StrongsComposition.SourceHuman, Part(1, "G1537", "prefix"), Part(2, "G4198", "stem"))).Shape!;

        shape.PrefixKeys.ShouldBe(["G1537"]);
        shape.RootKey.ShouldBe("G4198");
        shape.IsSimple.ShouldBeFalse();
    }

    [Fact]
    public void Greek_prefixes_keep_their_order_whatever_the_order_of_the_rows()
    {
        var shape = Translate(Links("G1607", StrongsComposition.SourceAi, Part(3, "G4198", "stem"), Part(2, "G1909", "prefix"), Part(1, "G1537", "prefix"))).Shape!;

        shape.PrefixKeys.ShouldBe(["G1537", "G1909"]);
    }

    [Fact]
    public void Greek_single_derivedFrom_is_the_root_without_prefixes()
    {
        var shape = Translate(Links("G0094", StrongsComposition.SourceTextParse, Part(1, "G1342", "derivedFrom"))).Shape!;

        shape.PrefixKeys.ShouldBeEmpty();
        shape.RootKey.ShouldBe("G1342");
    }

    [Fact]
    public void Greek_primitive_is_the_word_as_its_own_root()
    {
        var shape = Translate(Primitive("G1342")).Shape!;

        shape.IsSimple.ShouldBeTrue();
        shape.RootKey.ShouldBe("G1342");
        shape.PrefixKeys.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("compoundPart")]
    [InlineData("borrowedFrom")]
    [InlineData("variantOf")]
    public void Greek_kinds_without_a_vocab_shape_are_skipped(string kind)
    {
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, "G1342", kind))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
    }

    [Fact]
    public void Greek_a_prefix_that_is_not_a_preposition_is_skipped()
    {
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, "G2095", "prefix"), Part(2, "G1342", "stem"))).SkipReason.ShouldBe(CompositionVocabSkip.NotAPreposition);
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, null, "prefix", form: "ἀ-"), Part(2, "G1342", "stem"))).SkipReason.ShouldBe(CompositionVocabSkip.NotAPreposition);
    }

    [Fact]
    public void Greek_wrong_shapes_are_skipped()
    {
        // stem without prefix, derivedFrom with prefix, two stems, a root part, a prefix only
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, "G1342", "stem"))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, "G1537", "prefix"), Part(2, "G1342", "derivedFrom"))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, "G1342", "stem"), Part(2, "G4198", "stem"))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, "G1342", "root"))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
        Translate(Links("G0094", StrongsComposition.SourceHuman, Part(1, "G1537", "prefix"))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
    }

    [Fact]
    public void A_hedged_set_the_word_itself_and_roots_outside_the_lexicon_or_in_another_language_are_skipped()
    {
        Translate(Links("G0094", StrongsComposition.SourceAi, Part(1, "G1342", "derivedFrom", hedged: true))).SkipReason.ShouldBe(CompositionVocabSkip.Hedged);
        Translate(Links("G0094", StrongsComposition.SourceAi, Part(1, "G0094", "derivedFrom"))).SkipReason.ShouldBe(CompositionVocabSkip.SelfReference);
        Translate(Links("G0094", StrongsComposition.SourceAi, Part(1, "G9999", "derivedFrom"))).SkipReason.ShouldBe(CompositionVocabSkip.RootNotInLexicon);
        Translate(Links("G0094", StrongsComposition.SourceAi, Part(1, "H1255", "derivedFrom"))).SkipReason.ShouldBe(CompositionVocabSkip.RootLanguage);
    }

    [Fact]
    public void A_set_of_the_vocab_roots_is_never_written_back()
    {
        Translate(Links("G0094", StrongsComposition.SourceVocab, Part(1, "G1342", "derivedFrom"))).SkipReason.ShouldBe(CompositionVocabSkip.FromVocab);
        Translate(Primitive("H1254A", StrongsComposition.SourceVocab)).SkipReason.ShouldBe(CompositionVocabSkip.FromVocab);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("unknown")]
    public void Foreign_and_unknown_have_no_root(string outcome)
    {
        Translate(new CompositionWriteBackSet("G0094", StrongsComposition.SourceHuman, outcome, [])).SkipReason.ShouldBe(CompositionVocabSkip.OutcomeNoRoot);
    }

    [Fact]
    public void Hebrew_root_part_with_a_verb_key_gives_key_and_consonants()
    {
        var shape = Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, "H1254A", "root"))).Shape!;

        shape.RootKey.ShouldBe("H1254A");
        shape.RootLetters.ShouldBe("ברא");
        shape.PrefixKeys.ShouldBeEmpty();
    }

    [Fact]
    public void Hebrew_root_part_with_root_letters_only_gives_the_consonants()
    {
        var shape = Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, null, "root", form: "בָּרָא"))).Shape!;

        shape.RootKey.ShouldBeNull();
        shape.RootLetters.ShouldBe("ברא");
    }

    [Fact]
    public void Hebrew_primitive_verb_is_its_own_root_but_a_primitive_noun_is_skipped()
    {
        var shape = Translate(Primitive("H1254A")).Shape!;

        shape.IsSimple.ShouldBeTrue();
        shape.RootKey.ShouldBe("H1254A");
        shape.RootLetters.ShouldBe("ברא");
        Translate(Primitive("H1255")).SkipReason.ShouldBe(CompositionVocabSkip.NotAVerb);
    }

    [Fact]
    public void Hebrew_wrong_roots_are_skipped()
    {
        Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, "H1300", "stem"))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
        Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, "H1255", "root"))).SkipReason.ShouldBe(CompositionVocabSkip.SelfReference);
        Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, "H1300", "root"), Part(2, "H1301", "root"))).SkipReason.ShouldBe(CompositionVocabSkip.NoVocabShape);
        Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, "G1342", "root"))).SkipReason.ShouldBe(CompositionVocabSkip.RootLanguage);
        Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, "H1255x", "root"))).SkipReason.ShouldBe(CompositionVocabSkip.RootNotInLexicon);
        Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, null, "root", form: "ב"))).SkipReason.ShouldBe(CompositionVocabSkip.RootLetters);
    }

    [Fact]
    public void Hebrew_root_key_that_is_not_a_verb_is_skipped()
    {
        Translate(Links("H1301", StrongsComposition.SourceHuman, Part(1, "H1255", "root"))).SkipReason.ShouldBe(CompositionVocabSkip.NotAVerb);
    }

    [Fact]
    public void An_Aramaic_word_may_point_at_a_Hebrew_root_but_not_the_other_way_round()
    {
        Translate(Links("A0001", StrongsComposition.SourceHuman, Part(1, "H1254A", "root"))).Shape!.RootKey.ShouldBe("H1254A");
        Translate(Links("H1255", StrongsComposition.SourceHuman, Part(1, "A0002", "root"))).SkipReason.ShouldBe(CompositionVocabSkip.RootLanguage);
    }

    // ---- compare table ----------------------------------------------------------------------------------------------------------

    private static CompositionRootShape GreekShape() => new(["G1537"], "G4198", null, false);

    private static CompositionExistingRoot Existing(string origin, string[]? prefixKeys = null, string? rootKey = "G4198", string rootText = "πορεύομαι") => new(origin, prefixKeys ?? ["G1537"], rootKey, rootText);

    [Theory]
    [InlineData(StrongsComposition.SourceHuman, "manual")]
    [InlineData(StrongsComposition.SourceAi, "agent")]
    [InlineData(StrongsComposition.SourceTextParse, "prefill")]
    public void No_vocab_root_is_inserted_with_the_origin_of_the_source(string source, string origin)
    {
        var decision = CompositionVocabComparer.Decide(source, GreekShape(), null);

        decision.Action.ShouldBe(CompositionVocabAction.Insert);
        decision.Origin.ShouldBe(origin);
    }

    [Theory]
    [InlineData(StrongsComposition.SourceHuman, "manual")]
    [InlineData(StrongsComposition.SourceHuman, "agent")]
    [InlineData(StrongsComposition.SourceHuman, "prefill")]
    [InlineData(StrongsComposition.SourceAi, "manual")]
    [InlineData(StrongsComposition.SourceAi, "agent")]
    [InlineData(StrongsComposition.SourceTextParse, "prefill")]
    public void The_same_root_is_left_alone_whatever_the_origins(string source, string origin)
    {
        CompositionVocabComparer.Decide(source, GreekShape(), Existing(origin)).Action.ShouldBe(CompositionVocabAction.Unchanged);
    }

    [Theory]
    [InlineData(StrongsComposition.SourceHuman)]
    [InlineData(StrongsComposition.SourceAi)]
    [InlineData(StrongsComposition.SourceTextParse)]
    public void A_different_manual_root_is_never_touched_not_even_for_a_human_set(string source)
    {
        var decision = CompositionVocabComparer.Decide(source, GreekShape(), Existing("manual", rootKey: "G1234"));

        decision.Action.ShouldBe(CompositionVocabAction.Conflict);
        decision.Reason.ShouldBe(CompositionVocabComparer.ConflictManual);
        decision.Origin.ShouldBeNull();
    }

    [Theory]
    [InlineData("agent")]
    [InlineData("prefill")]
    public void A_different_root_is_replaced_by_a_human_set_and_becomes_manual(string origin)
    {
        var decision = CompositionVocabComparer.Decide(StrongsComposition.SourceHuman, GreekShape(), Existing(origin, rootKey: "G1234"));

        decision.Action.ShouldBe(CompositionVocabAction.Replace);
        decision.Origin.ShouldBe("manual");
    }

    [Theory]
    [InlineData(StrongsComposition.SourceAi, "agent")]
    [InlineData(StrongsComposition.SourceAi, "prefill")]
    [InlineData(StrongsComposition.SourceTextParse, "agent")]
    [InlineData(StrongsComposition.SourceTextParse, "prefill")]
    public void A_different_root_is_only_a_conflict_for_a_set_that_is_not_human(string source, string origin)
    {
        var decision = CompositionVocabComparer.Decide(source, GreekShape(), Existing(origin, rootKey: "G1234"));

        decision.Action.ShouldBe(CompositionVocabAction.Conflict);
        decision.Reason.ShouldBe(CompositionVocabComparer.ConflictOther);
    }

    [Fact]
    public void Different_prefix_keys_or_a_different_order_are_a_difference()
    {
        CompositionVocabComparer.Same(GreekShape(), Existing("agent", prefixKeys: [])).ShouldBeFalse();
        CompositionVocabComparer.Same(GreekShape(), Existing("agent", prefixKeys: ["G1909"])).ShouldBeFalse();
        CompositionVocabComparer.Same(new CompositionRootShape(["G1537", "G1909"], "G4198", null, false), Existing("agent", prefixKeys: ["G1909", "G1537"])).ShouldBeFalse();
    }

    [Fact]
    public void A_Hebrew_root_without_key_with_the_same_consonants_counts_as_the_same_root()
    {
        var shape = new CompositionRootShape([], "H1254A", "ברא", false);

        CompositionVocabComparer.Same(shape, new CompositionExistingRoot("prefill", [], null, "ברא")).ShouldBeTrue();
        CompositionVocabComparer.Same(shape, new CompositionExistingRoot("prefill", [], null, "דבר")).ShouldBeFalse();
        CompositionVocabComparer.Same(shape, new CompositionExistingRoot("prefill", [], "H1300", "ברא")).ShouldBeFalse();
    }

    [Fact]
    public void The_origin_of_the_vocab_source_and_unknown_sources_is_null()
    {
        CompositionVocabComparer.OriginOf(StrongsComposition.SourceVocab).ShouldBeNull();
        CompositionVocabComparer.OriginOf("other").ShouldBeNull();
    }
}
