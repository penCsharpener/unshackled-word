using UnshackledWord.Seeding.Derived;

namespace UnshackledWord.Tooling.SeedDb.Tests.Seeding;

/// <summary>The pure diff/merge of roadmap 0034.7: only confirmed text-parse rows are replaced, a higher source is never touched, a second run changes nothing.</summary>
public class StrongsCompositionMergeTests
{
    private static CompositionLinkResult Link(string parent, string component, short position = 1, string kind = "stem") => new(parent, component, null, kind, position, false, "strongs-dict");

    private static StrongsCompositionResult Result(IEnumerable<CompositionCheckResult> checks, IEnumerable<CompositionLinkResult> links, params CompositionLanguagePair[] pairs)
        => new([.. links], [.. checks], pairs, new StrongsCompositionReport());

    private static CompositionCheckResult Check(string key, string outcome = "links") => new(key, outcome, "strongs-dict");

    private static ExistingCompositionCheck OldCheck(string key, string source = "text-parse", string outcome = "links") => new(key, outcome, source);

    private static ExistingCompositionLink OldLink(string parent, string component, string source = "text-parse", short position = 1, string kind = "stem") => new(parent, component, null, kind, position, false, source);

    [Fact]
    public void A_new_key_is_added_with_its_check_and_links()
    {
        var diff = StrongsCompositionMerge.Plan(Result([Check("G1521")], [Link("G1521", "G1519"), Link("G1521", "G0071", 2)]), [], []);

        diff.Added.ShouldBe(["G1521"]);
        diff.ChecksToInsert.Count.ShouldBe(1);
        diff.LinksToInsert.Count.ShouldBe(2);
        diff.KeysToDelete.ShouldBeEmpty();
    }

    [Fact]
    public void The_same_set_a_second_time_changes_nothing()
    {
        var diff = StrongsCompositionMerge.Plan(Result([Check("G1521"), Check("G0001", "primitive")], [Link("G1521", "G1519")]),
            [OldCheck("G1521"), OldCheck("G0001", outcome: "primitive")], [OldLink("G1521", "G1519")]);

        diff.Changes.ShouldBe(0);
        diff.Unchanged.ShouldBe(2);
        diff.ChecksToInsert.ShouldBeEmpty();
        diff.LinksToInsert.ShouldBeEmpty();
    }

    [Fact]
    public void A_different_component_or_outcome_is_changed_and_the_old_rows_go()
    {
        var diff = StrongsCompositionMerge.Plan(Result([Check("G1521"), Check("G0002", "foreign")], [Link("G1521", "G9999")]),
            [OldCheck("G1521"), OldCheck("G0002", outcome: "primitive")], [OldLink("G1521", "G1519")]);

        diff.Changed.ShouldBe(["G0002", "G1521"]);
        diff.KeysToDelete.ShouldBe(["G0002", "G1521"], ignoreOrder: true);
        diff.LinksToInsert.Single().ComponentKey.ShouldBe("G9999");
    }

    [Fact]
    public void A_text_parse_set_the_builder_no_longer_produces_is_removed()
    {
        var diff = StrongsCompositionMerge.Plan(Result([], []), [OldCheck("G1521")], [OldLink("G1521", "G1519")]);

        diff.Removed.ShouldBe(["G1521"]);
        diff.KeysToDelete.ShouldBe(["G1521"]);
        diff.ChecksToInsert.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("human")]
    [InlineData("ai")]
    [InlineData("vocab")]
    public void A_confirmed_set_of_a_higher_source_is_never_touched(string source)
    {
        var diff = StrongsCompositionMerge.Plan(Result([Check("G1521")], [Link("G1521", "G9999")]), [OldCheck("G1521", source)], [OldLink("G1521", "G1519", source)]);

        diff.ProtectedKeys.ShouldBe(["G1521"]);
        diff.Changes.ShouldBe(0);
        diff.KeysToDelete.ShouldBeEmpty();
        diff.ChecksToInsert.ShouldBeEmpty();
        diff.LinksToInsert.ShouldBeEmpty();
    }

    [Fact]
    public void A_higher_source_is_not_removed_either_when_the_builder_has_no_result()
    {
        var diff = StrongsCompositionMerge.Plan(Result([], []), [OldCheck("G1521", "human")], [OldLink("G1521", "G1519", "human")]);

        diff.Changes.ShouldBe(0);
        diff.ProtectedKeys.ShouldBeEmpty();
    }

    [Fact]
    public void A_link_of_a_higher_source_without_a_check_row_protects_the_key()
    {
        var diff = StrongsCompositionMerge.Plan(Result([Check("G1521")], [Link("G1521", "G1519")]), [], [OldLink("G1521", "G1519", "ai")]);

        diff.ProtectedKeys.ShouldBe(["G1521"]);
        diff.Added.ShouldBeEmpty();
    }

    [Fact]
    public void Pairs_only_new_ones_are_written_other_sources_stay_and_stale_dictionary_pairs_go()
    {
        var diff = new StrongsCompositionDiff();
        var ids = new Dictionary<string, int> { ["G4670"] = 1, ["H5467"] = 2, ["G1116"] = 3, ["H6017"] = 4, ["G0001"] = 5, ["H0001"] = 6 };
        StrongsCompositionMerge.PlanPairs(diff,
            [new("G4670", "H5467"), new("G1116", "H6017"), new("G0001", "H9999")], ids,
            [new(1, 2, "both"), new(5, 6, "strongs-dict"), new(1, 4, "hebrew-text")]);

        diff.PairsToInsert.ShouldBe([new LanguagePairRow(3, 4)]);
        diff.PairsAlreadyPresent.ShouldBe(1);
        diff.PairsUnmapped.ShouldBe(1);
        diff.PairsToDelete.ShouldBe([new LanguagePairRow(5, 6)]);
    }
}
