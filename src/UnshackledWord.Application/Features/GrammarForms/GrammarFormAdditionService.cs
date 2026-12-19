namespace UnshackledWord.Application.Features.GrammarForms;

public enum GrammarFormAdditionOutcome
{
    Saved,

    /// <summary>No lemma group with this key, or no addition with this id.</summary>
    NotFound,

    /// <summary>Bad code, suffix, letters or Strong's variant (400).</summary>
    Invalid,

    /// <summary>The form is attested in the group (409, message with the count).</summary>
    Attested,

    /// <summary>The same form was already added (409).</summary>
    Duplicate,
}

public sealed record GrammarFormAdditionResult(GrammarFormAdditionOutcome Outcome, string? Message = null, GrammarFormAddition? Addition = null, int Occurrences = 0);

/// <summary>
/// Adds, changes and removes added forms (roadmap 0037.6b): checks the code against the lemma's part of speech and decoder and the letters of the language
/// (<see cref="GrammarFormAdditionRules"/>), refuses attested and duplicate forms; the repository writes the row, refreshes the group's <c>added</c> rows and the admin log in one transaction.
/// </summary>
public sealed class GrammarFormAdditionService
{
    private readonly IGrammarFormAdditionRepository _repository;
    private readonly ILemmaFormsReadRepository _groups;

    public GrammarFormAdditionService(IGrammarFormAdditionRepository repository, ILemmaFormsReadRepository groups)
    {
        _repository = repository;
        _groups = groups;
    }

    public async Task<GrammarFormAdditionResult> AddAsync(string lemmaKey, string? strongs, string? code, string? suffix, string? form, string? source, int actorUserId,
        string? gloss = null, CancellationToken token = default)
    {
        var group = await _groups.FindGroupAsync(lemmaKey, token);
        if (group is null)
        {
            return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.NotFound, $"Kein Lemma {lemmaKey}.");
        }

        if (gloss is not null && gloss.Trim().Length > 200)
        {
            return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Invalid, "Die deutsche Glosse ist zu lang (höchstens 200 Zeichen).");
        }

        var refused = await CheckAsync(group, strongs, code, suffix, form, source, null, token);

        // The same form as an open or rejected AI proposal: the maintainer's addition confirms that row (the unique key allows one row per form)
        if (refused.Result is { Outcome: GrammarFormAdditionOutcome.Duplicate, Addition: { } pending } && pending.Status != GrammarFormAdditionStatus.Confirmed
            && refused.Candidate is not null)
        {
            var confirmed = await _repository.UpdateAsync(pending, refused.Candidate, refused.Source!, actorUserId, gloss, token);

            return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Saved, Addition: confirmed);
        }

        if (refused.Result is not null)
        {
            return refused.Result;
        }

        var saved = await _repository.InsertAsync(group.LemmaKey, refused.Candidate!, refused.Source!, actorUserId, gloss, token);

        return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Saved, Addition: saved);
    }

    public async Task<GrammarFormAdditionResult> UpdateAsync(int id, string? strongs, string? code, string? suffix, string? form, string? source, int actorUserId,
        CancellationToken token = default)
    {
        var before = await _repository.GetAsync(id, token);
        var group = before is null ? null : await _groups.FindGroupAsync(before.LemmaKey, token);
        if (before is null || group is null)
        {
            return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.NotFound, before is null ? $"Keine ergänzte Form {id}." : $"Kein Lemma {before.LemmaKey}.");
        }

        var refused = await CheckAsync(group, strongs, code, suffix, form, source, id, token);
        if (refused.Result is not null)
        {
            return refused.Result;
        }

        var saved = await _repository.UpdateAsync(before, refused.Candidate!, refused.Source!, actorUserId, token: token);

        return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Saved, Addition: saved);
    }

    /// <summary>
    /// Review of one addition (roadmap 0037.10): <c>confirm</c> and <c>reject</c> set the status; <c>edit</c> saves the changed fields (null keeps the stored value)
    /// after the addition rules as confirmed/human. A proposal (or rejected row) whose form has become attested can only be rejected (<see cref="GrammarFormAdditionOutcome.Attested"/>).
    /// </summary>
    public async Task<GrammarFormAdditionResult> ReviewAsync(int id, GrammarFormAdditionReviewAction action, string? strongs, string? code, string? suffix, string? form,
        string? source, int actorUserId, CancellationToken token = default)
    {
        var before = await _repository.GetAsync(id, token);
        if (before is null)
        {
            return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.NotFound, $"Keine ergänzte Form {id}.");
        }

        var group = await _groups.FindGroupAsync(before.LemmaKey, token);
        var attested = group is null ? 0 : await _repository.CountAttestedAsync(group.Id, before.Code, before.Suffix, before.FormKey, token);
        var refusal = GrammarFormAdditionRules.ReviewRefusal(before, action, attested);
        if (refusal is not null)
        {
            return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Attested, refusal, before, attested);
        }

        switch (action)
        {
            case GrammarFormAdditionReviewAction.Edit:
                return await UpdateAsync(id, strongs ?? before.Strongs, code ?? before.Code, suffix ?? before.Suffix, form ?? before.Form, source ?? before.Source,
                    actorUserId, token);
            case GrammarFormAdditionReviewAction.Confirm when before.Status == GrammarFormAdditionStatus.Confirmed:
            case GrammarFormAdditionReviewAction.Reject when before.Status == GrammarFormAdditionStatus.Rejected:
                return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Saved, Addition: before);
            default:
                var status = action == GrammarFormAdditionReviewAction.Confirm ? GrammarFormAdditionStatus.Confirmed : GrammarFormAdditionStatus.Rejected;
                var saved = await _repository.SetStatusAsync(before, status, actorUserId, token);

                return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Saved, Addition: saved);
        }
    }

    public async Task<GrammarFormAdditionResult> DeleteAsync(int id, int actorUserId, CancellationToken token = default)
    {
        var before = await _repository.GetAsync(id, token);
        if (before is null)
        {
            return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.NotFound, $"Keine ergänzte Form {id}.");
        }

        await _repository.DeleteAsync(before, actorUserId, token);

        return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Saved, Addition: before);
    }

    private async Task<(GrammarFormAdditionResult? Result, GrammarFormAdditionCandidate? Candidate, string? Source)> CheckAsync(LemmaGroupInfo group, string? strongs,
        string? code, string? suffix, string? form, string? source, int? exceptId, CancellationToken token)
    {
        var trimmedSource = source?.Trim() ?? string.Empty;
        if (trimmedSource.Length > GrammarFormAdditionRules.MaxSource)
        {
            return (new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Invalid, $"Die Quelle ist länger als {GrammarFormAdditionRules.MaxSource} Zeichen."), null, null);
        }

        var candidate = GrammarFormAdditionRules.Check(group, strongs, code, suffix, form, out var error);
        if (candidate is null)
        {
            return (new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Invalid, error), null, null);
        }

        var attested = await _repository.CountAttestedAsync(group.Id, candidate.Code, candidate.Suffix, candidate.FormKey, token);
        if (attested > 0)
        {
            return (new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Attested, GrammarFormAdditionRules.AttestedMessage(attested), Occurrences: attested), null, null);
        }

        var duplicate = await _repository.FindDuplicateAsync(group.LemmaKey, candidate.Code, candidate.Suffix, candidate.FormKey, exceptId, token);
        if (duplicate is not null)
        {
            // Candidate and source travel along so AddAsync can confirm a pending proposal of the same form
            return (new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Duplicate, DuplicateMessage(duplicate), duplicate), candidate, trimmedSource);
        }

        return (null, candidate, trimmedSource);
    }

    private static string DuplicateMessage(GrammarFormAddition duplicate) => duplicate.Status switch
    {
        GrammarFormAdditionStatus.Proposed => "bereits vorgeschlagen",
        GrammarFormAdditionStatus.Rejected => "bereits verworfen",
        _ => "bereits ergänzt",
    };
}
