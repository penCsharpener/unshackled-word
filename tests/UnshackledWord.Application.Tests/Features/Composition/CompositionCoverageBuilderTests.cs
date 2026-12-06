using UnshackledWord.Application.Features.Composition.Coverage;

namespace UnshackledWord.Application.Tests.Features.Composition;

/// <summary>Roadmap 0034.14: the coverage response keeps the language order, lists all four sources and adds up to the lexicon size.</summary>
public class CompositionCoverageBuilderTests
{
    private static readonly CompositionCoverageRow[] Rows =
    [
        new(0, 11013, 100, 20, 3, 1, 5, 10884, 7),
        new(2, 11035, 400, 50, 9, 2, 4, 10570, 4),
    ];

    [Fact]
    public void Languages_come_in_the_order_greek_hebrew_aramaic_and_a_missing_language_is_empty()
    {
        var response = CompositionCoverageBuilder.Build(Rows, [], 0);

        response.Languages.Select(l => l.Language).ShouldBe(["greek", "hebrew", "aramaic"]);
        response.Languages[0].Lexicon.ShouldBe(11035);
        response.Languages[1].Lexicon.ShouldBe(11013);
        response.Languages[2].Lexicon.ShouldBe(0);
        response.Languages[2].Unchecked.ShouldBe(0);
    }

    [Fact]
    public void The_six_states_add_up_to_the_lexicon_and_the_open_proposals_are_not_part_of_the_sum()
    {
        var response = CompositionCoverageBuilder.Build(Rows, [], 0);

        response.Languages.ShouldAllBe(l => CompositionCoverageBuilder.Adds(l));
        response.Languages[1].OpenProposals.ShouldBe(7);
        response.Languages[1].Proposed.ShouldBe(5);
    }

    [Fact]
    public void A_sum_that_does_not_match_is_detected()
    {
        var broken = CompositionCoverageBuilder.Build([new(2, 10, 1, 1, 1, 1, 1, 1, 0)], [], 0);

        CompositionCoverageBuilder.Adds(broken.Languages[0]).ShouldBeFalse();
    }

    [Fact]
    public void Sources_always_list_the_four_sources_with_confirmed_and_proposed_counts()
    {
        CompositionCoverageSourceRow[] sources =
        [
            new(2, "confirmed", "text-parse", 300),
            new(2, "confirmed", "human", 12),
            new(2, "proposed", "ai", 40),
            new(0, "confirmed", "vocab", 99),
        ];

        var response = CompositionCoverageBuilder.Build(Rows, sources, 3);
        var greek = response.Languages[0].Sources;

        greek.Select(s => s.Source).ShouldBe(["text-parse", "vocab", "ai", "human"]);
        greek.Single(s => s.Source == "text-parse").Confirmed.ShouldBe(300);
        greek.Single(s => s.Source == "ai").Proposed.ShouldBe(40);
        greek.Single(s => s.Source == "vocab").Confirmed.ShouldBe(0);
        response.Languages[1].Sources.Single(s => s.Source == "vocab").Confirmed.ShouldBe(99);
        response.CheckKeysOutsideLexicon.ShouldBe(3);
    }
}
