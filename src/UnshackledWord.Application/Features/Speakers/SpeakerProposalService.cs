using System.Text.Json;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Features.Speakers;

public enum SpeakerProposalStatus
{
    Ok,

    /// <summary>A new suggestion was stored.</summary>
    Proposed,

    /// <summary>Nothing would change; the user's pending suggestion of the range was withdrawn.</summary>
    Withdrawn,
    BadRequest,
    NotFound,
    Stale,
}

public sealed record SpeakerProposalOutcome(SpeakerProposalStatus Status, string? Message = null, SpeakerProposalResponse? Proposal = null,
    SpeakerProposalPreviewResponse? Preview = null, GetSpeakerChapterResponse? Chapter = null);

/// <summary>
/// Suggestions of users for speaker tags (roadmap 0041.7), the pattern of the TSK proposals: suggest, own list, review (list, preview, accept, reject).
/// Accept and reject append to the admin log (actor = maintainer, target = author, details <c>{ proposalId, bibleBookId, chapter }</c>).
/// The role checks are the endpoints'.
/// </summary>
public sealed class SpeakerProposalService
{
    public const int MaxOwnItems = 200;
    public const string NothingToChange = "The suggestion would change nothing.";
    private const string StaleMessage = "This passage has been changed meanwhile.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ISpeakerProposalRepository _repository;
    private readonly ISpeakerTagRepository _tags;
    private readonly ISpeakerChapterRepository _words;
    private readonly IVerseMappingRepository _originals;
    private readonly ISpeakerChapterReadService _reader;
    private readonly IAdminLogRepository _adminLog;

    public SpeakerProposalService(ISpeakerProposalRepository repository, ISpeakerTagRepository tags, ISpeakerChapterRepository words,
        IVerseMappingRepository originals, ISpeakerChapterReadService reader, IAdminLogRepository adminLog)
    {
        _repository = repository;
        _tags = tags;
        _words = words;
        _originals = originals;
        _reader = reader;
        _adminLog = adminLog;
    }

    public async Task<SpeakerProposalOutcome> SuggestSaveAsync(int userId, SaveSpeakerTagsRequest request, CancellationToken token = default)
    {
        var speakerId = request.Narrator ? null : request.SpeakerId;
        if (speakerId is { } id && !await _tags.SpeakerExistsAsync(id, token))
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.BadRequest, "No speaker with this id.");
        }

        return await SuggestAsync(userId, request, false, speakerId, words => SpeakerTagRules.Set(words, speakerId), token);
    }

    public Task<SpeakerProposalOutcome> SuggestResetAsync(int userId, ResetSpeakerTagsRequest request, CancellationToken token = default) =>
        SuggestAsync(userId, request, true, null, SpeakerTagRules.Reset, token);

    private async Task<SpeakerProposalOutcome> SuggestAsync(int userId, SpeakerTagRangeRequest request, bool reset, int? speakerId,
        Func<IEnumerable<SpeakerStepValueRow>, List<SpeakerTagChange>> rule, CancellationToken token)
    {
        var originals = await OriginalsAsync(request.BibleBookId, request.Chapter, token);
        var (first, end) = SpeakerTagService.Locate(originals, request);
        if (first < 0 || end < 0)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.NotFound, "The chapter has no such original word.");
        }

        if (end < first)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.BadRequest, "The range ends before it starts.");
        }

        var hebrew = RevisionSql.IsHebrew(request.BibleBookId);
        var chapterIds = originals.Select(o => o.Id).ToList();
        // the addresses of the ends do not change under the lock, only the values do
        var ends = await _words.GetStepValuesAsync(hebrew, [originals[first].Id, originals[end].Id], token);
        var target = new SpeakerProposalTarget(userId, request.BibleBookId, request.Chapter,
            SpeakerProposalRules.Ref(ends.Single(w => w.StepWordId == originals[first].Id)),
            SpeakerProposalRules.Ref(ends.Single(w => w.StepWordId == originals[end].Id)));
        var version = string.IsNullOrEmpty(request.TagVersion) ? null : request.TagVersion;

        SpeakerProposalPlan? plan = null;
        var stored = await _repository.ProposeAsync(target, chapterIds, words =>
        {
            if (SpeakerTagRules.Version(words) != version)
            {
                return plan = new SpeakerProposalPlan(true, null);
            }

            var range = SpeakerProposalRules.Range(originals, words, first, end);
            var changes = rule(range);
            return plan = new SpeakerProposalPlan(false, changes.Count == 0
                ? null
                : new SpeakerProposalDraft(reset, speakerId, SpeakerProposalRules.BaseHash(range), SpeakerProposalRules.Snapshot(originals, range, changes)));
        }, token);

        if (plan!.Stale)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.Stale, StaleMessage);
        }

        if (plan.Draft is not null)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.Proposed, Proposal: ToResponse(stored!));
        }

        return stored is null
            ? new SpeakerProposalOutcome(SpeakerProposalStatus.BadRequest, NothingToChange)
            : new SpeakerProposalOutcome(SpeakerProposalStatus.Withdrawn, Proposal: ToResponse(stored),
                Chapter: await _reader.GetChapterAsync(request.BibleBookId, request.Chapter, request.Level, null, token));
    }

    public async Task<MySpeakerProposalsResponse> ListMineAsync(int userId, int? bibleBookId, int? chapter, CancellationToken token = default)
    {
        var rows = await _repository.GetOfUserAsync(userId, bibleBookId, chapter, MaxOwnItems, token);
        return new MySpeakerProposalsResponse
        {
            Proposals = rows.Select(ToResponse).ToList(),
            Speakers = await SpeakersAsync(rows.Where(r => r.SpeakerId is not null).Select(r => r.SpeakerId!.Value), token),
        };
    }

    public async Task<SpeakerProposalReviewListResponse> ListAsync(int page, int pageSize, CancellationToken token = default)
    {
        var (rows, total, pending) = await _repository.ListAsync((page - 1) * pageSize, pageSize, token);

        var chapters = new Dictionary<(int, int), (List<ChapterOriginalWordRow> Originals, IReadOnlyList<SpeakerStepValueRow> Words)>();
        var items = new List<SpeakerProposalReviewItemResponse>(rows.Count);
        foreach (var row in rows)
        {
            if (!chapters.TryGetValue((row.BibleBookId, row.Chapter), out var chapter))
            {
                chapter = await ChapterAsync(row.BibleBookId, row.Chapter, token);
                chapters[(row.BibleBookId, row.Chapter)] = chapter;
            }

            var texts = chapter.Originals.ToDictionary(o => o.Id, o => o.Original);
            var byRef = chapter.Words.ToDictionary(SpeakerProposalRules.Ref, w => texts.GetValueOrDefault(w.StepWordId));
            var item = new SpeakerProposalReviewItemResponse
            {
                AuthorUserId = row.UserId,
                AuthorDisplayName = row.AuthorDisplayName,
                DecidedByDisplayName = row.DecidedByDisplayName,
                Stale = row.State == SpeakerProposalStates.Pending
                        && SpeakerProposalRules.BaseHash(SpeakerProposalRules.Range(chapter.Originals, chapter.Words, row.First, row.Last)) != row.BaseHash,
                Words = row.Words.Select(w => new SpeakerProposalWordResponse
                {
                    Verse = w.Verse,
                    Position = w.Position,
                    Occurrence = w.AddressOccurrence,
                    Text = byRef.GetValueOrDefault(new SpeakerWordRef(w.LxxRefId, w.Position, w.Occurrence)),
                    Before = ToValue(w.Before),
                    After = ToValue(w.After),
                }).ToList(),
            };
            Fill(item, row);
            items.Add(item);
        }

        var ids = items.SelectMany(i => i.Words.SelectMany(w => new[] { w.Before, w.After })
                .SelectMany(v => v is null ? [] : (v.Alternatives ?? []).Concat(v.SpeakerId is { } s ? [s] : []))
                .Concat(i.SpeakerId is { } wanted ? [wanted] : []))
            .ToList();
        return new SpeakerProposalReviewListResponse
        {
            Proposals = items, Speakers = await SpeakersAsync(ids, token), Total = total, Pending = pending, Page = page, PageSize = pageSize,
        };
    }

    /// <summary>The chapter with and without a pending suggestion, for the German words of a level and the original words.</summary>
    public async Task<SpeakerProposalOutcome> PreviewAsync(int id, int level, CancellationToken token = default)
    {
        var proposal = await _repository.GetAsync(id, token);
        if (proposal is null)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.NotFound, "No such proposal.");
        }

        if (proposal.State != SpeakerProposalStates.Pending)
        {
            return NotPending(proposal);
        }

        var chapter = await ChapterAsync(proposal.BibleBookId, proposal.Chapter, token);
        var range = SpeakerProposalRules.Range(chapter.Originals, chapter.Words, proposal.First, proposal.Last);
        var preview = Changes(proposal, range).ToDictionary(c => c.StepWordId, c => c.After);
        return new SpeakerProposalOutcome(SpeakerProposalStatus.Ok, Preview: new SpeakerProposalPreviewResponse
        {
            Before = (await _reader.GetChapterAsync(proposal.BibleBookId, proposal.Chapter, level, null, token))!,
            After = (await _reader.GetChapterAsync(proposal.BibleBookId, proposal.Chapter, level, preview, token))!,
        });
    }

    public async Task<SpeakerProposalOutcome> AcceptAsync(int actorId, int id, CancellationToken token = default)
    {
        var proposal = await _repository.GetAsync(id, token);
        if (proposal is null)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.NotFound, "No such proposal.");
        }

        var originals = await OriginalsAsync(proposal.BibleBookId, proposal.Chapter, token);
        var decision = await _repository.AcceptAsync(id, actorId, originals.Select(o => o.Id).ToList(), words =>
        {
            var range = SpeakerProposalRules.Range(originals, words, proposal.First, proposal.Last);
            return range.Count == 0 || SpeakerProposalRules.BaseHash(range) != proposal.BaseHash ? null : Changes(proposal, range);
        }, token);

        return await DecidedAsync(actorId, AdminLogActions.SpeakerProposalAccepted, decision, token);
    }

    public async Task<SpeakerProposalOutcome> RejectAsync(int actorId, int id, string reason, CancellationToken token = default) =>
        await DecidedAsync(actorId, AdminLogActions.SpeakerProposalRejected, await _repository.RejectAsync(id, actorId, reason.Trim(), token), token);

    private async Task<SpeakerProposalOutcome> DecidedAsync(int actorId, string action, SpeakerProposalDecision decision, CancellationToken token)
    {
        switch (decision.Status)
        {
            case SpeakerDecisionStatus.NotFound:
                return new SpeakerProposalOutcome(SpeakerProposalStatus.NotFound, "No such proposal.");
            case SpeakerDecisionStatus.NotPending:
                return NotPending(decision.Proposal!);
            case SpeakerDecisionStatus.Stale:
                return new SpeakerProposalOutcome(SpeakerProposalStatus.Stale, StaleMessage);
        }

        var proposal = decision.Proposal!;
        var details = JsonSerializer.Serialize(new { proposalId = proposal.Id, proposal.BibleBookId, proposal.Chapter }, Json);
        await _adminLog.AppendAsync(new AdminLogEntry(actorId, action, proposal.UserId, null, details), null, token);
        return new SpeakerProposalOutcome(SpeakerProposalStatus.Ok, Proposal: ToResponse(proposal));
    }

    private static SpeakerProposalOutcome NotPending(SpeakerProposalRecord proposal) =>
        new(SpeakerProposalStatus.BadRequest, $"The proposal is not pending (state {proposal.State}).");

    private static List<SpeakerTagChange> Changes(SpeakerProposalRecord proposal, IReadOnlyList<SpeakerStepValueRow> range) =>
        proposal.Reset ? SpeakerTagRules.Reset(range) : SpeakerTagRules.Set(range, proposal.SpeakerId);

    private async Task<List<ChapterOriginalWordRow>> OriginalsAsync(int bibleBookId, int chapter, CancellationToken token) =>
        (await _originals.GetChapterOriginalWordsAsync(RevisionSql.IsHebrew(bibleBookId), bibleBookId, chapter, token))
        .OrderBy(o => o.HebRefId).ThenBy(o => o.Position).ThenBy(o => o.Id)
        .ToList();

    private async Task<(List<ChapterOriginalWordRow> Originals, IReadOnlyList<SpeakerStepValueRow> Words)> ChapterAsync(int bibleBookId, int chapter,
        CancellationToken token)
    {
        var originals = await OriginalsAsync(bibleBookId, chapter, token);
        return (originals, await _words.GetStepValuesAsync(RevisionSql.IsHebrew(bibleBookId), originals.Select(o => o.Id).ToList(), token));
    }

    private async Task<List<SpeakerResponse>> SpeakersAsync(IEnumerable<int> ids, CancellationToken token)
    {
        var wanted = ids.Distinct().ToList();
        return wanted.Count == 0
            ? []
            : (await _words.GetSpeakersAsync(wanted, token))
            .Select(s => new SpeakerResponse { Id = s.Id, Key = s.Key, NameDe = s.NameDe, NameEn = s.NameEn, ColorRank = s.ColorRank })
            .ToList();
    }

    private static SpeakerWordValueResponse? ToValue(SpeakerValue? value) => value is null
        ? null
        : new SpeakerWordValueResponse
        {
            SpeakerId = value.SpeakerId, Alternatives = value.AlternativeIds.Count == 0 ? null : value.AlternativeIds.ToList(), Origin = value.Origin,
        };

    public static SpeakerProposalResponse ToResponse(SpeakerProposalRecord proposal)
    {
        var response = new SpeakerProposalResponse();
        Fill(response, proposal);
        return response;
    }

    private static void Fill(SpeakerProposalResponse response, SpeakerProposalRecord proposal)
    {
        static SpeakerWordAddress Address(SpeakerProposalWord w) => new() { Verse = w.Verse, Position = w.Position, Occurrence = w.AddressOccurrence };

        response.Id = proposal.Id;
        response.BibleBookId = proposal.BibleBookId;
        response.Chapter = proposal.Chapter;
        response.From = Address(proposal.Words[0]);
        response.To = Address(proposal.Words[^1]);
        response.SpeakerId = proposal.SpeakerId;
        response.Narrator = !proposal.Reset && proposal.SpeakerId is null;
        response.Reset = proposal.Reset;
        response.State = proposal.State;
        response.CreatedAt = proposal.CreatedAt;
        response.DecidedAt = proposal.DecidedAt;
        response.Reason = proposal.Reason;
    }
}
