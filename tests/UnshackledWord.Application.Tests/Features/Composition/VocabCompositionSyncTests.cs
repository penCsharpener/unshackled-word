using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Sync;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Tests.Features.Composition;

/// <summary>Roadmap 0034.10: the pure translation of vocab roots into composition sets, the decision against the stored sets, the priority and the root siblings.</summary>
public class VocabCompositionSyncTests
{
    private static readonly Dictionary<string, int> Lexicon = new()
    {
        ["G1537"] = CompositionLanguage.Greek,   // ἐκ
        ["G4198"] = CompositionLanguage.Greek,   // πορεύομαι
        ["G1607"] = CompositionLanguage.Greek,   // ἐκπορεύομαι
        ["G2095"] = CompositionLanguage.Greek,   // εὐ-
        ["G0094"] = CompositionLanguage.Greek,   // ἄδικος
        ["G1342"] = CompositionLanguage.Greek,   // δίκαιος
        ["G3004G"] = CompositionLanguage.Greek,
        ["G3004H"] = CompositionLanguage.Greek,
        ["G9001"] = CompositionLanguage.Greek,   // not a preposition
        ["H1254A"] = CompositionLanguage.Hebrew, // בָּרָא
        ["H1255"] = CompositionLanguage.Hebrew,  // a noun of the root
        ["H1900"] = CompositionLanguage.Hebrew,
        ["A0001"] = CompositionLanguage.Aramaic, // the lexicon uses H for Aramaic; the id is what counts
    };

    private static int? LanguageOf(string key) => Lexicon.TryGetValue(key, out var language) ? language : null;

    private static VocabCompositionRoot Root(string key, string lang = "G", string origin = "prefill", string? rootKey = null, string[]? prefixKeys = null, string? prefixes = null, string? letters = null, string? main = null) =>
        new(key, main ?? key, lang, origin, rootKey, letters, prefixes, prefixKeys ?? []);

    private static VocabCompositionTranslation Translate(VocabCompositionRoot root) => VocabCompositionTranslator.Translate(root, LanguageOf);

    [Fact]
    public void Greek_prefix_and_root_become_prefix_and_stem_confirmed()
    {
        var plan = Translate(Root("G1607", rootKey: "G4198", prefixKeys: ["G1537"], prefixes: "ἐκ")).Plan!;

        plan.Status.ShouldBe(StrongsComposition.Confirmed);
        plan.Outcome.ShouldBe(StrongsComposition.Links);
        plan.Parts.Select(p => (p.Position, p.ComponentKey, p.Kind)).ShouldBe([(1, "G1537", "prefix"), (2, "G4198", "stem")]);
    }

    [Fact]
    public void Greek_two_prefixes_keep_their_order_and_the_stem_is_last()
    {
        Lexicon["G1909"] = CompositionLanguage.Greek;
        var plan = Translate(Root("G0094", rootKey: "G4198", prefixKeys: ["G1537", "G1909"], prefixes: "ἐκ+ἐπί")).Plan!;

        plan.Parts.Select(p => (p.ComponentKey, p.Kind)).ShouldBe([("G1537", "prefix"), ("G1909", "prefix"), ("G4198", "stem")]);
    }

    [Fact]
    public void Greek_eu_prefix_key_is_allowed_beside_the_prepositions()
    {
        Translate(Root("G0094", rootKey: "G1342", prefixKeys: ["G2095"], prefixes: "εὐ")).Plan!.Parts[0].ComponentKey.ShouldBe("G2095");
    }

    [Fact]
    public void Greek_without_prefix_and_other_root_is_derivedFrom()
    {
        var plan = Translate(Root("G0094", rootKey: "G1342")).Plan!;

        plan.Parts.ShouldHaveSingleItem().Kind.ShouldBe("derivedFrom");
    }

    [Fact]
    public void Greek_root_of_the_word_itself_is_primitive_only_for_a_reviewed_root()
    {
        Translate(Root("G0094", rootKey: "G0094")).Plan!.Outcome.ShouldBe(StrongsComposition.Primitive);
        Translate(Root("G0094", origin: "manual", rootKey: "G0094")).Plan!.Status.ShouldBe(StrongsComposition.Confirmed);
        Translate(Root("G0094", origin: "agent", rootKey: "G0094")).SkipReason.ShouldBe(VocabCompositionSkip.AgentPrimitive);
    }

    [Fact]
    public void A_variant_key_of_an_entry_that_is_its_own_root_is_primitive_too()
    {
        Translate(Root("G3004H", rootKey: "G3004G", main: "G3004G")).Plan!.Outcome.ShouldBe(StrongsComposition.Primitive);
    }

    [Fact]
    public void Agent_roots_are_proposed()
    {
        Translate(Root("G1607", origin: "agent", rootKey: "G4198", prefixKeys: ["G1537"], prefixes: "ἐκ")).Plan!.Status.ShouldBe(StrongsComposition.Proposed);
    }

    [Theory]
    [InlineData("prefixes without keys")]
    public void Prefix_text_without_keys_is_not_treated_as_no_prefix(string reason)
    {
        Translate(Root("G1607", rootKey: "G4198", prefixes: "ἐκ")).SkipReason.ShouldBe(reason);
    }

    [Fact]
    public void Uncertain_rows_give_no_set()
    {
        Translate(Root("G1607", rootKey: null, prefixKeys: ["G1537"], prefixes: "ἐκ")).SkipReason.ShouldBe(VocabCompositionSkip.RootWithoutKey);
        Translate(Root("G1607", rootKey: "G7777", prefixKeys: ["G1537"], prefixes: "ἐκ")).SkipReason.ShouldBe(VocabCompositionSkip.RootNotInLexicon);
        Translate(Root("G1607", rootKey: "H1254A", prefixKeys: ["G1537"], prefixes: "ἐκ")).SkipReason.ShouldBe(VocabCompositionSkip.RootLanguage);
        Translate(Root("G1607", rootKey: "G4198", prefixKeys: ["G9001"], prefixes: "x")).SkipReason.ShouldBe(VocabCompositionSkip.PrefixInvalid);
        Translate(Root("G1607", rootKey: "G4198", prefixKeys: ["G7777"], prefixes: "x")).SkipReason.ShouldBe(VocabCompositionSkip.PrefixInvalid);
        Translate(Root("G1607", rootKey: "G1607", prefixKeys: ["G1537"], prefixes: "ἐκ")).SkipReason.ShouldBe(VocabCompositionSkip.RootIsSelf);
        Translate(Root("G1607", origin: "other", rootKey: "G4198")).SkipReason.ShouldBe(VocabCompositionSkip.UnknownOrigin);
        Translate(Root("G7777", rootKey: "G4198")).SkipReason.ShouldBe(VocabCompositionSkip.KeyNotInLexicon);
        Translate(Root("G1607", lang: "H", rootKey: "G4198")).SkipReason.ShouldBe(VocabCompositionSkip.LanguageMismatch);
    }

    [Fact]
    public void Hebrew_verb_that_is_its_own_root_is_primitive()
    {
        Translate(Root("H1254A", "H", rootKey: "H1254A")).Plan!.Outcome.ShouldBe(StrongsComposition.Primitive);
    }

    [Fact]
    public void Hebrew_noun_with_a_root_key_gets_a_root_part()
    {
        var plan = Translate(Root("H1255", "H", rootKey: "H1254A")).Plan!;

        plan.Parts.ShouldHaveSingleItem().ShouldBe(new CompositionPlanPart(1, "H1254A", null, "root", false));
    }

    [Fact]
    public void Hebrew_root_without_a_key_becomes_a_form_of_consonants()
    {
        var plan = Translate(Root("H1255", "H", letters: "בָּרָא")).Plan!;

        plan.Parts.ShouldHaveSingleItem().ShouldBe(new CompositionPlanPart(1, null, "ברא", "root", false));
        Translate(Root("H1255", "H", letters: "א")).SkipReason.ShouldBe(VocabCompositionSkip.RootLetters);
        Translate(Root("H1255", "H")).SkipReason.ShouldBe(VocabCompositionSkip.RootWithoutKey);
    }

    [Fact]
    public void An_Aramaic_word_may_have_a_Hebrew_root_but_a_Hebrew_word_not_an_Aramaic_one()
    {
        Lexicon["A0002"] = CompositionLanguage.Aramaic;
        Translate(Root("A0002", "H", rootKey: "H1254A")).Plan!.Parts[0].ComponentKey.ShouldBe("H1254A");
        Translate(Root("H1255", "H", rootKey: "A0001")).SkipReason.ShouldBe(VocabCompositionSkip.RootLanguage);
    }

    private static CompositionExistingSet Set(string source, string outcome, params (string? Key, string Kind)[] parts) =>
        new(source, outcome, parts.Select(p => new CompositionExistingPart(p.Key, null, p.Kind)).ToList());

    private static VocabCompositionPlan Links(string status = "confirmed") =>
        new("G1607", status, "links", [new CompositionPlanPart(1, "G1537", null, "prefix", false), new CompositionPlanPart(2, "G4198", null, "stem", false)]);

    private static readonly CompositionExistingSet SameParts = Set("text-parse", "links", ("G1537", "prefix"), ("G4198", "stem"));
    private static readonly CompositionExistingSet OtherParts = Set("text-parse", "links", ("G1537", "prefix"), ("G9999", "stem"));

    [Fact]
    public void No_stored_set_inserts_a_confirmed_plan_and_proposes_a_proposed_plan()
    {
        VocabCompositionDecider.Decide(Links(), null, null).Action.ShouldBe(VocabCompositionAction.InsertConfirmed);
        VocabCompositionDecider.Decide(Links("proposed"), null, null).Action.ShouldBe(VocabCompositionAction.WriteProposed);
    }

    [Theory]
    [InlineData("human")]
    [InlineData("ai")]
    public void A_human_or_confirmed_ai_set_is_never_touched(string source)
    {
        var decision = VocabCompositionDecider.Decide(Links(), Set(source, "links", ("G1", "prefix")), null);

        decision.Action.ShouldBe(VocabCompositionAction.Skip);
        decision.Reason.ShouldBe(VocabCompositionSkip.HigherSource);
    }

    [Fact]
    public void A_text_parse_set_that_agrees_is_left_alone_and_one_that_disagrees_makes_a_proposal()
    {
        VocabCompositionDecider.Decide(Links(), SameParts, null).Action.ShouldBe(VocabCompositionAction.Unchanged);

        var decision = VocabCompositionDecider.Decide(Links(), OtherParts, null);
        decision.Action.ShouldBe(VocabCompositionAction.WriteProposed);
        decision.Disagrees.ShouldBeTrue();
    }

    [Fact]
    public void A_text_parse_unknown_is_replaced_by_a_confirmed_plan()
    {
        VocabCompositionDecider.Decide(Links(), Set("text-parse", "unknown"), null).Action.ShouldBe(VocabCompositionAction.ReplaceConfirmed);
    }

    [Fact]
    public void A_confirmed_vocab_set_is_refreshed_when_it_differs_and_kept_otherwise()
    {
        VocabCompositionDecider.Decide(Links(), SameParts with { Source = "vocab" }, null).Action.ShouldBe(VocabCompositionAction.Unchanged);
        VocabCompositionDecider.Decide(Links(), OtherParts with { Source = "vocab" }, null).Action.ShouldBe(VocabCompositionAction.ReplaceConfirmed);
        VocabCompositionDecider.Decide(Links("proposed"), OtherParts with { Source = "vocab" }, null).Reason.ShouldBe(VocabCompositionSkip.KeptConfirmedVocab);
    }

    [Fact]
    public void A_pending_proposal_of_another_source_is_never_replaced_and_a_vocab_proposal_is_refreshed()
    {
        VocabCompositionDecider.Decide(Links(), OtherParts, Set("ai", "links", ("G5", "stem"))).Reason.ShouldBe(VocabCompositionSkip.ProposalPending);
        VocabCompositionDecider.Decide(Links(), OtherParts, SameParts with { Source = "vocab" }).Action.ShouldBe(VocabCompositionAction.Unchanged);
        VocabCompositionDecider.Decide(Links(), OtherParts, OtherParts with { Source = "vocab" }).Action.ShouldBe(VocabCompositionAction.WriteProposed);
    }

    [Fact]
    public void Primitive_is_never_proposed_against_a_set_with_links()
    {
        var primitive = new VocabCompositionPlan("G0094", "confirmed", "primitive", []);

        VocabCompositionDecider.Decide(primitive, null, null).Action.ShouldBe(VocabCompositionAction.InsertConfirmed);
        VocabCompositionDecider.Decide(primitive, Set("text-parse", "primitive"), null).Action.ShouldBe(VocabCompositionAction.Unchanged);
        VocabCompositionDecider.Decide(primitive, Set("text-parse", "links", ("G1", "derivedFrom")), null).Reason.ShouldBe(VocabCompositionSkip.PrimitiveDiffers);
        VocabCompositionDecider.Decide(primitive, Set("text-parse", "unknown"), null).Action.ShouldBe(VocabCompositionAction.ReplaceConfirmed);
    }

    [Fact]
    public void Form_parts_compare_by_normalized_form()
    {
        var plan = new VocabCompositionPlan("H1255", "confirmed", "links", [new CompositionPlanPart(1, null, "ברא", "root", false)]);
        var stored = new CompositionExistingSet("text-parse", "links", [new CompositionExistingPart(null, "בָּרָא", "root")]);

        VocabCompositionDecider.Decide(plan, stored, null).Action.ShouldBe(VocabCompositionAction.Unchanged);
    }

    [Fact]
    public void Priority_is_the_vocab_rank_then_the_occurrences_then_nothing()
    {
        CompositionPriority.Of(3, 50_000).ShouldBe(3);
        CompositionPriority.Of(null, 29_000)!.Value.ShouldBeLessThan(CompositionPriority.Of(null, 12)!.Value);
        CompositionPriority.Of(8_045, 1)!.Value.ShouldBeLessThan(CompositionPriority.Of(null, 29_707)!.Value);
        CompositionPriority.Of(null, 0).ShouldBeNull();
        CompositionPriority.Of(null, null).ShouldBeNull();
    }

    [Fact]
    public void A_run_starts_with_the_most_frequent_words()
    {
        CompositionSelectable Entry(string key, long? priority) => new(key, CompositionLanguage.Greek, false, [], priority);
        var order = CompositionBatchOrder.Order(
            [Entry("G0001", null), Entry("G0002", CompositionPriority.Of(null, 10)), Entry("G0003", CompositionPriority.Of(2, null)), Entry("G0004", CompositionPriority.Of(1, null)), Entry("G0005", CompositionPriority.Of(null, 900))],
            CompositionLanguage.Greek);

        order.Select(e => e.Key).ShouldBe(["G0004", "G0003", "G0005", "G0002", "G0001"]);
    }

    [Fact]
    public void Siblings_are_the_eight_most_frequent_others_with_their_composition_text()
    {
        var family = Enumerable.Range(1, 12).Select(i => new CompositionFamilyMember($"G{i:D4}", $"w{i}", null, 100 - i, i == 11 ? "σύν + μαρτυρέω" : null)).Append(new CompositionFamilyMember("G9999", "self", null, 1, null));

        var siblings = CompositionSiblings.Build("G9999", family);

        siblings.Count.ShouldBe(8);
        siblings.Select(s => s.Key).ShouldBe(["G0012", "G0011", "G0010", "G0009", "G0008", "G0007", "G0006", "G0005"]);
        siblings[1].Composition.ShouldBe("σύν + μαρτυρέω");
    }

    [Fact]
    public void Composition_text_joins_the_words_and_keeps_a_form_as_written()
    {
        CompositionSiblings.Render([("G4862", null), (null, "ἀ-"), ("G3140", null)], k => k == "G4862" ? "σύν" : null).ShouldBe("σύν + ἀ- + G3140");
        CompositionSiblings.Render([], _ => null).ShouldBeNull();
    }
}
