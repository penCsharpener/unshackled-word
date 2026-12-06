using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Vocab;

namespace UnshackledWord.Application.Features.Composition.Sync;

public enum VocabCompositionAction
{
    /// <summary>Nothing to write: the stored set already is the plan (or the text parse agrees with it).</summary>
    Unchanged,

    /// <summary>Write the plan as a new confirmed set (no confirmed set exists).</summary>
    InsertConfirmed,

    /// <summary>Replace the confirmed <c>text-parse</c> or <c>vocab</c> set by the plan.</summary>
    ReplaceConfirmed,

    /// <summary>Write the plan as the proposed set (a former proposed <c>vocab</c> set is replaced).</summary>
    WriteProposed,

    /// <summary>No row; <see cref="VocabCompositionDecision.Reason"/> says why.</summary>
    Skip,
}

/// <param name="Disagrees">The confirmed text-parse set says something else; the maintainer sees the entry in the job result.</param>
public sealed record VocabCompositionDecision(VocabCompositionAction Action, string? Reason = null, bool Disagrees = false);

/// <summary>
/// Pure decision of the vocab to composition sync: what to do with a translated plan given the stored confirmed and proposed set of the key
/// (docs/roadmaps/0034-word-composition/07-vocab.md, section 1). Source order <c>human</c> &gt; confirmed <c>ai</c> &gt; <c>vocab</c> &gt; <c>text-parse</c> &gt; proposed <c>ai</c>:
/// a writer never replaces a higher source. The vocab set replaces a confirmed <c>text-parse</c> set only where that set knows nothing (<c>unknown</c>); where the
/// two disagree the vocab set becomes a proposal (it never overrides), and where they agree nothing is written.
/// </summary>
public static class VocabCompositionDecider
{
    public static VocabCompositionDecision Decide(VocabCompositionPlan plan, CompositionExistingSet? confirmed, CompositionExistingSet? proposed)
    {
        var primitive = plan.Outcome == StrongsComposition.Primitive;
        var confirmedPlan = plan.Status == StrongsComposition.Confirmed;

        if (confirmed is null)
        {
            return confirmedPlan ? new VocabCompositionDecision(VocabCompositionAction.InsertConfirmed) : Propose(plan, proposed, disagrees: false);
        }

        if (confirmed.Source is StrongsComposition.SourceHuman or StrongsComposition.SourceAi)
        {
            return Skip(VocabCompositionSkip.HigherSource);
        }

        if (confirmed.Source == StrongsComposition.SourceVocab)
        {
            if (!confirmedPlan)
            {
                return Skip(VocabCompositionSkip.KeptConfirmedVocab);
            }

            return Same(confirmed, plan) ? new VocabCompositionDecision(VocabCompositionAction.Unchanged) : new VocabCompositionDecision(VocabCompositionAction.ReplaceConfirmed);
        }

        // confirmed text-parse set
        if (Same(confirmed, plan))
        {
            return new VocabCompositionDecision(VocabCompositionAction.Unchanged);
        }

        if (confirmed.Outcome == StrongsComposition.Unknown)
        {
            return confirmedPlan ? new VocabCompositionDecision(VocabCompositionAction.ReplaceConfirmed) : Propose(plan, proposed, disagrees: false);
        }

        // "primitive" is a claim about the absence of a derivation: never proposed against a set that has one
        return primitive ? Skip(VocabCompositionSkip.PrimitiveDiffers) : Propose(plan, proposed, disagrees: true);
    }

    private static VocabCompositionDecision Propose(VocabCompositionPlan plan, CompositionExistingSet? proposed, bool disagrees)
    {
        if (proposed is null)
        {
            return new VocabCompositionDecision(VocabCompositionAction.WriteProposed, null, disagrees);
        }

        if (proposed.Source != StrongsComposition.SourceVocab)
        {
            return new VocabCompositionDecision(VocabCompositionAction.Skip, VocabCompositionSkip.ProposalPending, disagrees);
        }

        return Same(proposed, plan)
            ? new VocabCompositionDecision(VocabCompositionAction.Unchanged, null, disagrees)
            : new VocabCompositionDecision(VocabCompositionAction.WriteProposed, null, disagrees);
    }

    private static VocabCompositionDecision Skip(string reason) => new(VocabCompositionAction.Skip, reason);

    /// <summary>Same outcome and the same parts (kind, key or normalized form) in the same order; the source is not compared.</summary>
    public static bool Same(CompositionExistingSet existing, VocabCompositionPlan plan) =>
        existing.Outcome == plan.Outcome
        && existing.Parts.Count == plan.Parts.Count
        && existing.Parts.Zip(plan.Parts).All(x => x.First.Kind == x.Second.Kind
            && x.First.ComponentKey == x.Second.ComponentKey
            && (x.First.ComponentForm is null
                ? x.Second.ComponentForm is null
                : x.Second.ComponentForm is not null && VocabText.Normalize(x.First.ComponentForm) == VocabText.Normalize(x.Second.ComponentForm)));
}
