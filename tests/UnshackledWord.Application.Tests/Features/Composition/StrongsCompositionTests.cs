using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Domain.Models.Dbo.Composition;

namespace UnshackledWord.Application.Tests.Features.Composition;

/// <summary>Roadmap 0034.2: the key rule of the CHECK constraints, the composition state and the merge of variant sets.</summary>
public class StrongsCompositionTests
{
    [Theory]
    [InlineData("G1909", true)]
    [InlineData("G20194", true)]
    [InlineData("H1254A", true)]
    [InlineData("H2148v", true)]
    [InlineData("G0001G", true)]
    [InlineData("G26", false)]
    [InlineData("g1909", false)]
    [InlineData("X1909", false)]
    [InlineData("G123456", false)]
    [InlineData("H1254AB", false)]
    [InlineData("G1909\n", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidKey_matches_the_constraint(string? key, bool valid) =>
        StrongsComposition.IsValidKey(key).ShouldBe(valid);

    [Fact]
    public void State_without_confirmed_outcome_is_unchecked() =>
        StrongsComposition.State([]).ShouldBe(StrongsComposition.Unchecked);

    [Fact]
    public void State_prefers_links_then_primitive_foreign_unknown()
    {
        StrongsComposition.State(["unknown", "links", "primitive"]).ShouldBe("links");
        StrongsComposition.State(["unknown", "foreign", "primitive"]).ShouldBe("primitive");
        StrongsComposition.State(["unknown", "foreign"]).ShouldBe("foreign");
        StrongsComposition.State(["unknown"]).ShouldBe("unknown");
        StrongsComposition.State(["bogus"]).ShouldBe(StrongsComposition.Unchecked);
    }

    [Fact]
    public void Set_orders_by_position_and_keeps_a_shared_component_once()
    {
        var set = new StrongsCompositionSet(
            [
                Part("H1870H", 2, "H1980"),
                Part("H1870G", 2, "H1980"),
                Part("H1870G", 1, null, "ד"),
                Part("H1870H", 1, "H0001"),
            ],
            [Check("H1870G", "links"), Check("H1870H", "unknown")]);

        set.Parts.Select(x => (x.ParentKey, x.ComponentKey ?? x.ComponentForm)).ShouldBe([("H1870G", "ד"), ("H1870H", "H0001"), ("H1870G", "H1980")]);
        set.State.ShouldBe("links");
    }

    [Fact]
    public void Empty_set_is_unchecked()
    {
        StrongsCompositionSet.Empty.Parts.ShouldBeEmpty();
        StrongsCompositionSet.Empty.State.ShouldBe(StrongsComposition.Unchecked);
    }

    [Fact]
    public void Entry_state_ignores_a_proposal()
    {
        var proposedOnly = new StrongsCompositionEntry("G1872", [], [Check("G1872", "links", StrongsComposition.Proposed)]);
        proposedOnly.State.ShouldBe(StrongsComposition.Unchecked);
        proposedOnly.CheckOf(StrongsComposition.Proposed).ShouldNotBeNull();
        proposedOnly.CheckOf(StrongsComposition.Confirmed).ShouldBeNull();

        var both = new StrongsCompositionEntry("G1872", [], [Check("G1872", "links", StrongsComposition.Proposed), Check("G1872", "primitive")]);
        both.State.ShouldBe("primitive");
    }

    private static StrongsCompositionPartRow Part(string parent, short position, string? key, string? form = null) => new()
    {
        ParentKey = parent,
        Position = position,
        ComponentKey = key,
        ComponentForm = form,
        Kind = StrongsComposition.KindRoot,
        Source = StrongsComposition.SourceTextParse,
    };

    private static StrongsCompositionCheckDbo Check(string key, string outcome, string status = StrongsComposition.Confirmed) => new()
    {
        Key = key,
        Status = status,
        Outcome = outcome,
        Source = StrongsComposition.SourceTextParse,
    };
}
