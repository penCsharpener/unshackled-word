namespace UnshackledWord.Application.Features.GrammarForms.FormFill;

public enum FormFillOutcome
{
    /// <summary>A valid form: <see cref="FormFillVerdict.Candidate"/> is ready to store as a proposal.</summary>
    Accepted,

    /// <summary>The model said the word has no such form (reported, stored nowhere).</summary>
    Null,

    /// <summary>The form broke a rule (<see cref="FormFillVerdict.Reason"/>).</summary>
    Rejected,
}

public sealed record FormFillVerdict(FormFillSlot Slot, FormFillOutcome Outcome, GrammarFormAdditionCandidate? Candidate = null, string? Reason = null, string? Form = null);

/// <summary>An answered code that was not asked (reported, never stored).</summary>
public sealed record FormFillExtra(string Code, string Reason);

public sealed record FormFillCheck(IReadOnlyList<FormFillVerdict> Verdicts, IReadOnlyList<FormFillExtra> Extras);

/// <summary>
/// Checks the answer of one <c>form-fill</c> call against the asked slots (roadmap 0037.11, pure). Per slot: answered exactly once (a missing or contradictory answer is
/// rejected), <c>null</c> is a valid answer (reported, not stored); a form must pass the addition rules of 0037.6b (code fits the part of speech, letters of the
/// language), must not be attested in the group and must not exist as an addition. The slot code is the asked one; an unknown code is an extra (reported, not stored).
/// </summary>
public static class FormFillValidator
{
    public const string Missing = "No answer for this slot.";
    public const string Twice = "More than one form for this slot.";
    public const string Extra = "Slot not in the package.";
    public const string Empty = "Empty form: answer null when there is no such form.";
    public const string Attested = "This form is attested in the texts for this code.";
    public const string Duplicate = "This form was already added or proposed for this code.";

    public static FormFillCheck Check(FormFillGroupPlan plan, IReadOnlyList<FormFillSlot> asked, IReadOnlyList<FormFillAnswer> answers)
    {
        var askedCodes = asked.Select(s => s.Code).ToHashSet(StringComparer.Ordinal);
        var byCode = answers.GroupBy(a => a.Code).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var verdicts = new List<FormFillVerdict>();

        foreach (var slot in asked)
        {
            if (!byCode.TryGetValue(slot.Code, out var given))
            {
                verdicts.Add(new FormFillVerdict(slot, FormFillOutcome.Rejected, Reason: Missing));

                continue;
            }

            if (given.Select(g => g.Form?.Trim()).Distinct(StringComparer.Ordinal).Count() > 1)
            {
                verdicts.Add(new FormFillVerdict(slot, FormFillOutcome.Rejected, Reason: Twice));

                continue;
            }

            verdicts.Add(CheckForm(plan, slot, given[0].Form));
        }

        var extras = byCode.Keys.Where(c => !askedCodes.Contains(c)).Select(c => new FormFillExtra(c, Extra)).ToList();

        return new FormFillCheck(verdicts, extras);
    }

    private static FormFillVerdict CheckForm(FormFillGroupPlan plan, FormFillSlot slot, string? form)
    {
        if (form is null)
        {
            return new FormFillVerdict(slot, FormFillOutcome.Null);
        }

        if (string.IsNullOrWhiteSpace(form))
        {
            return new FormFillVerdict(slot, FormFillOutcome.Rejected, Reason: Empty, Form: form);
        }

        var candidate = GrammarFormAdditionRules.Check(plan.Group, null, slot.Code, string.Empty, form, out var error);

        if (candidate is null)
        {
            return new FormFillVerdict(slot, FormFillOutcome.Rejected, Reason: error, Form: form);
        }

        if (plan.AttestedKeys.Contains((candidate.Code, candidate.FormKey)))
        {
            return new FormFillVerdict(slot, FormFillOutcome.Rejected, Reason: Attested, Form: form);
        }

        if (plan.AdditionKeys.Contains((candidate.Code, candidate.FormKey)))
        {
            return new FormFillVerdict(slot, FormFillOutcome.Rejected, Reason: Duplicate, Form: form);
        }

        return new FormFillVerdict(slot, FormFillOutcome.Accepted, candidate, Form: form);
    }
}
