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

        var saved = await _repository.UpdateAsync(before, refused.Candidate!, refused.Source!, actorUserId, token);

        return new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Saved, Addition: saved);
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
            return (new GrammarFormAdditionResult(GrammarFormAdditionOutcome.Duplicate, "bereits ergänzt", duplicate), null, null);
        }

        return (null, candidate, trimmedSource);
    }
}
