using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Application.Features.Composition.Review;

public enum CompositionReviewOutcome
{
    Ok,

    /// <summary>The key is not in the lexicon (and holds no composition rows).</summary>
    NotFound,

    /// <summary>The key has no proposal to confirm or reject.</summary>
    NoProposal,

    /// <summary>The confirmed set is <c>human</c>; confirming over it needs the explicit <c>replaceHuman</c>.</summary>
    HumanProtected,

    /// <summary>A component chain would lead back to the word.</summary>
    Cycle,

    /// <summary>A rule of the answer validator or of the request fails (the messages say which).</summary>
    Invalid,
}

public sealed class CompositionReviewResult<T>
{
    public CompositionReviewOutcome Outcome { get; init; }
    public T? Value { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];

    public static CompositionReviewResult<T> Ok(T value) => new() { Outcome = CompositionReviewOutcome.Ok, Value = value };

    public static CompositionReviewResult<T> Fail(CompositionReviewOutcome outcome, params string[] errors) => new() { Outcome = outcome, Errors = errors };
}

/// <summary>
/// The review and the human editor of the word composition (roadmap 0034.13, docs/roadmaps/0034-word-composition/06-ai-mode.md "Review and confirm", 08-api.md).
/// <list type="bullet">
/// <item><b>Edit</b> saves a <c>human</c> set, confirmed at once, validated by the same <see cref="CompositionAnswerValidator"/> as the AI answer (a human may name any lexicon key: it is not
/// held to the package's candidates, and the note is optional) and the cycle check. A proposal of the key is discarded (the human decided).</item>
/// <item><b>Confirm</b> moves the proposed set over the confirmed one in one transaction (replacing the old confirmed set whatever its source, except a <c>human</c> set, which needs the explicit
/// <c>replaceHuman</c> and is never replaced by a bulk confirm). A proposal is re-checked for cycles against the confirmed sets of today.</item>
/// <item><b>Reject</b> deletes the proposal and its check row, nothing else.</item>
/// </list>
/// Every stored proposal is high confidence (a low answer is flagged in the run report, never written), so the bulk confirm of a run's "high" proposals is every proposal of the run that passes these checks.
/// </summary>
public sealed class CompositionReviewService
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;
    public const int MaxKeys = 500;
    public const int MaxParts = 10;

    /// <summary>The STEP lexicon text of the review dialog is shortened to this many characters.</summary>
    public const int MaxDefinitionLength = 3000;

    /// <summary>The answer validator wants a note for links; a maintainer need not give one, so the validator sees this and the stored note stays empty.</summary>
    private const string NoteForValidator = "maintainer";

    private readonly ICompositionReviewRepository _repository;

    public CompositionReviewService(ICompositionReviewRepository repository)
    {
        _repository = repository;
    }

    // ---- reads -------------------------------------------------------------------------------------------------------------------------

    public async Task<CompositionReviewResult<CompositionEntryResponse>> GetEntryAsync(string key, CancellationToken token = default)
    {
        if (!StrongsComposition.IsValidKey(key))
        {
            return CompositionReviewResult<CompositionEntryResponse>.Fail(CompositionReviewOutcome.Invalid, $"'{key}' is not a Strong's key (G0094, H1254A).");
        }

        var entry = (await BuildAsync([key], token)).Single();

        return entry.Language is null && entry.Confirmed is null && entry.Proposed is null
            ? CompositionReviewResult<CompositionEntryResponse>.Fail(CompositionReviewOutcome.NotFound, $"{key} is not in the lexicon.")
            : CompositionReviewResult<CompositionEntryResponse>.Ok(entry);
    }

    /// <summary>The English lexicon texts of one entry for the review dialog: STEP lexicon text (markup stripped, shortened) and the Strong's dictionary row of the base number.</summary>
    public async Task<CompositionReviewResult<CompositionLexiconTextResponse>> GetLexiconTextAsync(string key, CancellationToken token = default)
    {
        if (!StrongsComposition.IsValidKey(key))
        {
            return CompositionReviewResult<CompositionLexiconTextResponse>.Fail(CompositionReviewOutcome.Invalid, $"'{key}' is not a Strong's key (G0094, H1254A).");
        }

        var baseKey = CompositionLexiconIndex.TryNumber(key, out var letter, out var number) ? $"{letter}{number:D4}" : null;
        var text = await _repository.GetLexiconTextAsync(key, baseKey, token);
        var (definition, truncated) = LexiconTextCleaner.Clean(text.Lexicon, MaxDefinitionLength);

        if (definition.Length == 0 && text.Derivation is null && text.StrongsDef is null && text.KjvDef is null)
        {
            return CompositionReviewResult<CompositionLexiconTextResponse>.Fail(CompositionReviewOutcome.NotFound, $"{key} has no lexicon text.");
        }

        return CompositionReviewResult<CompositionLexiconTextResponse>.Ok(new CompositionLexiconTextResponse
        {
            Key = key,
            Definition = definition.Length == 0 ? null : definition,
            DefinitionTruncated = truncated ? true : null,
            Derivation = Blank(text.Derivation),
            StrongsDef = Blank(text.StrongsDef),
            KjvDef = Blank(text.KjvDef),
        });

        static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public async Task<CompositionReviewResult<ListCompositionProposalsResponse>> ListAsync(ListCompositionProposalsRequest request, CancellationToken token = default)
    {
        int? languageId = null;

        if (!string.IsNullOrWhiteSpace(request.Lang))
        {
            languageId = CompositionReviewMapper.LanguageId(request.Lang);

            if (languageId is null)
            {
                return CompositionReviewResult<ListCompositionProposalsResponse>.Fail(CompositionReviewOutcome.Invalid, "lang must be greek, hebrew or aramaic.");
            }
        }

        var page = Math.Max(1, request.Page);
        var size = Math.Clamp(request.PageSize, 1, MaxPageSize);
        var found = await _repository.ListProposedKeysAsync(languageId, request.RunId, (page - 1) * size, size, token);

        return CompositionReviewResult<ListCompositionProposalsResponse>.Ok(new ListCompositionProposalsResponse
        {
            Total = found.Total,
            Page = page,
            PageSize = size,
            Entries = await BuildAsync(found.Keys, token),
        });
    }

    // ---- edit --------------------------------------------------------------------------------------------------------------------------

    public async Task<CompositionReviewResult<CompositionEntryResponse>> SaveHumanAsync(PutCompositionEntryRequest request, int userId, CancellationToken token = default)
    {
        var key = request.Strongs?.Trim() ?? string.Empty;

        if (!StrongsComposition.IsValidKey(key))
        {
            return Fail(CompositionReviewOutcome.Invalid, $"'{key}' is not a Strong's key (G0094, H1254A).");
        }

        var parts = request.Parts ?? [];

        if (parts.Count > MaxParts)
        {
            return Fail(CompositionReviewOutcome.Invalid, $"At most {MaxParts} parts are allowed.");
        }

        var answerParts = parts.Select((p, i) => new CompositionAnswerPart(p.Kind?.Trim() ?? string.Empty, Blank(p.Key), Blank(p.Form), i + 1, p.Hedged)).ToList();
        var partKeys = answerParts.Where(p => p.Key is not null).Select(p => p.Key!).Distinct(StringComparer.Ordinal).ToList();
        var lexicon = (await _repository.GetLexiconAsync([key, .. partKeys], token)).ToDictionary(l => l.Key, StringComparer.Ordinal);

        if (!lexicon.TryGetValue(key, out var self))
        {
            return Fail(CompositionReviewOutcome.NotFound, $"{key} is not in the lexicon.");
        }

        var graph = await _repository.GetConfirmedGraphAsync(partKeys, token);

        if (CompositionCycleCheck.FindCycle(key, partKeys.Where(k => k != key), graph) is { } cycle)
        {
            return Fail(CompositionReviewOutcome.Cycle, CompositionCycleCheck.Message(cycle));
        }

        var candidates = partKeys.Where(k => k != key && lexicon.ContainsKey(k)).Select(k => new CompositionCandidate(k, lexicon[k].Word, lexicon[k].Gloss)).ToList();
        var input = new CompositionInput(key, self.LanguageId, self.Word, self.Transliteration, self.Gloss, Candidates: candidates);
        var context = new CompositionValidationContext(lexicon.Values.Select(l => new CompositionLexiconKey(l.Key, l.LanguageId)), graph);
        var note = Blank(request.Note);
        var answer = new CompositionAnswerRow(key, request.Outcome?.Trim() ?? string.Empty, "high", answerParts, note ?? NoteForValidator);
        var verdict = CompositionAnswerValidator.Check(input, answer, context);

        if (verdict.Kind != CompositionVerdictKind.Accept || verdict.Plan is null)
        {
            return Fail(CompositionReviewOutcome.Invalid, verdict.Reason ?? "The set is not valid.");
        }

        await _repository.SaveHumanAsync(key, verdict.Plan with { Note = note }, userId, token);

        return CompositionReviewResult<CompositionEntryResponse>.Ok((await BuildAsync([key], token)).Single());
    }

    // ---- confirm and reject ------------------------------------------------------------------------------------------------------------

    public async Task<CompositionReviewResult<CompositionReviewResponse>> ConfirmAsync(ConfirmCompositionProposalsRequest request, int userId, CancellationToken token = default)
    {
        var explicitKeys = Normalize(request.Keys);
        var byRun = request.RunId is not null;

        if (explicitKeys.Count > 0 == byRun)
        {
            return CompositionReviewResult<CompositionReviewResponse>.Fail(CompositionReviewOutcome.Invalid, "Give either keys or runId (with confidence high), not both and not neither.");
        }

        if (byRun && !string.Equals(request.Confidence, CompositionReviewMapper.HighConfidence, StringComparison.OrdinalIgnoreCase))
        {
            return CompositionReviewResult<CompositionReviewResponse>.Fail(CompositionReviewOutcome.Invalid, "A bulk confirm needs confidence \"high\".");
        }

        if (explicitKeys.Count > MaxKeys)
        {
            return CompositionReviewResult<CompositionReviewResponse>.Fail(CompositionReviewOutcome.Invalid, $"At most {MaxKeys} keys at once.");
        }

        var keys = byRun ? await _repository.GetProposedKeysOfRunAsync(request.RunId!.Value, token) : explicitKeys;
        var single = !byRun && keys.Count == 1;
        var replaceHuman = request.ReplaceHuman && single;
        var response = new CompositionReviewResponse();
        (CompositionReviewOutcome Outcome, string Reason)? lastFailure = null;

        foreach (var key in keys)
        {
            var (outcome, reason) = await ConfirmOneAsync(key, userId, replaceHuman, token);

            if (outcome == CompositionReviewOutcome.Ok)
            {
                response.Done.Add(key);
            }
            else
            {
                response.Skipped.Add(new CompositionReviewSkip { Key = key, Reason = reason });
                lastFailure = (outcome, reason);
            }
        }

        // one explicit key that failed is an error the row can show; a list or a bulk reports what it skipped
        if (single && lastFailure is { } failure)
        {
            return CompositionReviewResult<CompositionReviewResponse>.Fail(failure.Outcome, failure.Reason);
        }

        if (!byRun)
        {
            response.Entries = await BuildAsync(response.Done, token);
        }

        return CompositionReviewResult<CompositionReviewResponse>.Ok(response);
    }

    public async Task<CompositionReviewResult<CompositionReviewResponse>> RejectAsync(RejectCompositionProposalsRequest request, CancellationToken token = default)
    {
        var keys = Normalize(request.Keys);

        if (keys.Count == 0 || keys.Count > MaxKeys)
        {
            return CompositionReviewResult<CompositionReviewResponse>.Fail(CompositionReviewOutcome.Invalid, $"Give 1 to {MaxKeys} keys.");
        }

        var response = new CompositionReviewResponse();

        foreach (var key in keys)
        {
            if (await _repository.RejectAsync(key, token))
            {
                response.Done.Add(key);
            }
            else
            {
                response.Skipped.Add(new CompositionReviewSkip { Key = key, Reason = NoProposalReason(key) });
            }
        }

        if (keys.Count == 1 && response.Skipped.Count == 1)
        {
            return CompositionReviewResult<CompositionReviewResponse>.Fail(CompositionReviewOutcome.NoProposal, response.Skipped[0].Reason);
        }

        response.Entries = await BuildAsync(response.Done, token);

        return CompositionReviewResult<CompositionReviewResponse>.Ok(response);
    }

    private async Task<(CompositionReviewOutcome Outcome, string Reason)> ConfirmOneAsync(string key, int userId, bool replaceHuman, CancellationToken token)
    {
        var entry = (await _repository.GetEntriesAsync([key], token)).SingleOrDefault();
        var proposed = entry?.CheckOf(StrongsComposition.Proposed);

        if (entry is null || proposed is null)
        {
            return (CompositionReviewOutcome.NoProposal, NoProposalReason(key));
        }

        if (entry.CheckOf(StrongsComposition.Confirmed)?.Source == StrongsComposition.SourceHuman && !replaceHuman)
        {
            return (CompositionReviewOutcome.HumanProtected, HumanReason(key));
        }

        // the confirmed sets may have changed since the AI run: the chain is checked again, against what is confirmed today
        var components = entry.LinksOf(StrongsComposition.Proposed).Where(l => l.ComponentKey is not null).Select(l => l.ComponentKey!).ToList();
        var graph = await _repository.GetConfirmedGraphAsync(components, token);

        if (CompositionCycleCheck.FindCycle(key, components, graph) is { } cycle)
        {
            return (CompositionReviewOutcome.Cycle, CompositionCycleCheck.Message(cycle));
        }

        return await _repository.ConfirmAsync(key, userId, replaceHuman, token) switch
        {
            CompositionMoveStatus.Confirmed => (CompositionReviewOutcome.Ok, string.Empty),
            CompositionMoveStatus.HumanProtected => (CompositionReviewOutcome.HumanProtected, HumanReason(key)),
            _ => (CompositionReviewOutcome.NoProposal, NoProposalReason(key)),
        };
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------

    private async Task<List<CompositionEntryResponse>> BuildAsync(IReadOnlyCollection<string> keys, CancellationToken token)
    {
        if (keys.Count == 0)
        {
            return [];
        }

        var found = (await _repository.GetEntriesAsync(keys, token)).ToDictionary(e => e.Key, StringComparer.Ordinal);
        var entries = keys.Select(k => found.GetValueOrDefault(k) ?? new StrongsCompositionEntry(k, [], [])).ToList();
        var lexiconKeys = entries.Select(e => e.Key).Concat(entries.SelectMany(CompositionReviewMapper.ComponentKeys)).Distinct(StringComparer.Ordinal).ToList();
        var lexicon = (await _repository.GetLexiconAsync(lexiconKeys, token)).ToDictionary(l => l.Key, StringComparer.Ordinal);

        return entries.Select(e => CompositionReviewMapper.ToResponse(e, lexicon)).ToList();
    }

    private static string NoProposalReason(string key) => $"{key} has no proposal.";

    private static string HumanReason(string key) =>
        $"{key} has a human set; confirming the proposal would replace it. Send replaceHuman to do that on purpose; a bulk confirm never does.";

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> Normalize(IEnumerable<string>? keys) =>
        (keys ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).Distinct(StringComparer.Ordinal).ToList();

    private static CompositionReviewResult<CompositionEntryResponse> Fail(CompositionReviewOutcome outcome, string error) =>
        CompositionReviewResult<CompositionEntryResponse>.Fail(outcome, error);
}
