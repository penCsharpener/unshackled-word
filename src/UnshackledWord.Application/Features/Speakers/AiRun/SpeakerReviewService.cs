using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>Review of the items of <c>speaker-tag</c> runs: list, preview, accept, change, reject (roadmap 0041.8c). The role check is the endpoint's.</summary>
public sealed class SpeakerReviewService
{
    public const string Accept = "accept";
    public const string Change = "change";
    public const string Reject = "reject";
    public const string UnknownSpeaker = "No speaker with this id.";

    private readonly ISpeakerReviewRepository _repository;
    private readonly ISpeakerTagRepository _tags;
    private readonly ISpeakerChapterRepository _words;
    private readonly ISpeakerRunDataRepository _data;
    private readonly IVerseMappingRepository _originals;
    private readonly ISpeakerChapterReadService _reader;

    public SpeakerReviewService(ISpeakerReviewRepository repository, ISpeakerTagRepository tags, ISpeakerChapterRepository words,
        ISpeakerRunDataRepository data, IVerseMappingRepository originals, ISpeakerChapterReadService reader)
    {
        _repository = repository;
        _tags = tags;
        _words = words;
        _data = data;
        _originals = originals;
        _reader = reader;
    }

    public async Task<SpeakerRunProposalListResponse> ListAsync(ListSpeakerRunProposalsRequest request, CancellationToken token = default)
    {
        var filter = new SpeakerRunItemFilter(request.State, request.BibleBookId, request.RunId, request.Confidence);
        var (rows, total) = await _repository.ListAsync(filter, (request.Page - 1) * request.PageSize, request.PageSize, token);
        var speakers = rows.Count == 0 ? [] : (await _data.GetSpeakersAsync(token)).ToDictionary(s => s.Id);
        var chapters = new Dictionary<(int, int), (List<ChapterOriginalWordRow> Originals, IReadOnlyList<SpeakerStepValueRow> Words)>();
        var items = new List<SpeakerRunProposalResponse>(rows.Count);

        foreach (var row in rows)
        {
            if (!chapters.TryGetValue((row.BibleBookId, row.Chapter), out var chapter))
            {
                var originals = await OriginalsAsync(row.BibleBookId, row.Chapter, token);
                var values = await _words.GetStepValuesAsync(RevisionSql.IsHebrew(row.BibleBookId), originals.Select(o => o.Id).ToList(), token);
                chapters[(row.BibleBookId, row.Chapter)] = chapter = (originals, values);
            }

            var texts = chapter.Originals.DistinctBy(o => o.Id).ToDictionary(o => o.Id, o => o.Original);
            var byRef = chapter.Words.DistinctBy(SpeakerProposalRules.Ref)
                .ToDictionary(SpeakerProposalRules.Ref, w => texts.GetValueOrDefault(w.StepWordId));
            items.Add(new SpeakerRunProposalResponse
            {
                Id = row.Id,
                RunId = row.AgentRunId,
                Model = row.Model,
                BibleBookId = row.BibleBookId,
                Chapter = row.Chapter,
                Kind = row.Kind,
                SpeakerId = row.SpeakerId,
                Name = row.Name,
                SuggestedSpeakerId = SpeakerSuggestion.ByName(row.Name, speakers.Values),
                Confidence = row.Confidence,
                Reason = row.Reason,
                State = row.State,
                FinalSpeakerId = row.FinalSpeakerId,
                Stale = row.State == SpeakerRunItemStates.Pending && SpeakerReviewRules.IsStale(row, chapter.Words),
                Words = row.Words.Select(w => new SpeakerProposalWordResponse
                {
                    Verse = w.Verse,
                    Position = w.Position,
                    Occurrence = w.AddressOccurrence,
                    Text = byRef.GetValueOrDefault(new SpeakerWordRef(w.LxxRefId, w.Position, w.Occurrence)),
                    Before = ToValue(w.Before),
                    After = ToValue(w.After),
                }).ToList(),
                CreatedAt = row.CreatedAt,
                DecidedAt = row.DecidedAt,
                DecidedByDisplayName = row.DecidedByDisplayName,
            });
        }

        var named = items.SelectMany(i => i.Words.SelectMany(w => new[] { w.Before, w.After })
                .SelectMany(v => v is null ? [] : (v.Alternatives ?? []).Concat(v.SpeakerId is { } s ? [s] : []))
                .Concat(new[] { i.SpeakerId, i.FinalSpeakerId, i.SuggestedSpeakerId }.OfType<int>()))
            .ToHashSet();

        return new SpeakerRunProposalListResponse
        {
            Proposals = items,
            Speakers = named.Where(speakers.ContainsKey).Order().Select(id => speakers[id])
                .Select(s => new SpeakerResponse { Id = s.Id, Key = s.Key, NameDe = s.NameDe, NameEn = s.NameEn, ColorRank = s.ColorRank })
                .ToList(),
            Total = total,
            Pending = await _repository.CountPendingAsync(token),
            Page = request.Page,
            PageSize = request.PageSize,
        };
    }

    /// <summary>The chapter with and without a pending item, for the German words of a level and the original words.</summary>
    public async Task<SpeakerProposalOutcome> PreviewAsync(int id, int level, CancellationToken token = default)
    {
        if (await _repository.GetAsync(id, token) is not { } item)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.NotFound, "No such proposal.");
        }

        if (item.State != SpeakerRunItemStates.Pending)
        {
            return new SpeakerProposalOutcome(SpeakerProposalStatus.BadRequest, $"The proposal is not pending (state {item.State ?? item.Kind}).");
        }

        var originals = await OriginalsAsync(item.BibleBookId, item.Chapter, token);
        var values = await _words.GetStepValuesAsync(RevisionSql.IsHebrew(item.BibleBookId), originals.Select(o => o.Id).ToList(), token);
        var changes = SpeakerTagRules.Set(SpeakerReviewRules.Words(item, values), item.SpeakerId, SpeakerTagRules.AiSource)
            .ToDictionary(c => c.StepWordId, c => c.After);

        return new SpeakerProposalOutcome(SpeakerProposalStatus.Ok, Preview: new SpeakerProposalPreviewResponse
        {
            Before = (await _reader.GetChapterAsync(item.BibleBookId, item.Chapter, level, null, token))!,
            After = (await _reader.GetChapterAsync(item.BibleBookId, item.Chapter, level, changes, token))!,
        });
    }

    /// <summary>One transaction per id, one after the other; null = the speaker of a change does not exist.</summary>
    public async Task<DecideSpeakerRunProposalsResponse?> DecideAsync(int maintainerId, DecideSpeakerRunProposalsRequest request,
        CancellationToken token = default)
    {
        var change = request.Action == Change;
        var chosen = request.Narrator ? null : request.SpeakerId;

        if (change && chosen is { } speaker && !await _tags.SpeakerExistsAsync(speaker, token))
        {
            return null;
        }

        var chapters = new Dictionary<(int, int), List<int>>();
        var response = new DecideSpeakerRunProposalsResponse();

        foreach (var id in request.Ids)
        {
            response.Results.Add(new SpeakerRunDecisionResult { Id = id, Status = StatusName(await DecideOneAsync(id)) });
        }

        response.Pending = await _repository.CountPendingAsync(token);
        return response;

        async Task<SpeakerDecisionStatus> DecideOneAsync(int id)
        {
            if (await _repository.GetAsync(id, token) is not { } item)
            {
                return SpeakerDecisionStatus.NotFound;
            }

            if (!chapters.TryGetValue((item.BibleBookId, item.Chapter), out var ids))
            {
                chapters[(item.BibleBookId, item.Chapter)] = ids =
                    (await OriginalsAsync(item.BibleBookId, item.Chapter, token)).Select(o => o.Id).ToList();
            }

            var decision = request.Action switch
            {
                Accept => new SpeakerRunItemDecision(SpeakerRunItemStates.Accepted, null),
                Change => new SpeakerRunItemDecision(SpeakerRunItemStates.Changed, chosen),
                _ => new SpeakerRunItemDecision(SpeakerRunItemStates.Rejected, null),
            };

            return await _repository.DecideAsync(id, maintainerId, decision, ids,
                (locked, words) => change
                    ? SpeakerReviewRules.Changes(locked, words, chosen, SpeakerTagRules.HumanSource)
                    : SpeakerReviewRules.Changes(locked, words, locked.SpeakerId, SpeakerTagRules.AiSource), token);
        }
    }

    private static string StatusName(SpeakerDecisionStatus status) => status switch
    {
        SpeakerDecisionStatus.Ok => "ok",
        SpeakerDecisionStatus.Stale => "stale",
        SpeakerDecisionStatus.NotPending => "notPending",
        _ => "notFound",
    };

    private async Task<List<ChapterOriginalWordRow>> OriginalsAsync(int bibleBookId, int chapter, CancellationToken token) =>
        (await _originals.GetChapterOriginalWordsAsync(RevisionSql.IsHebrew(bibleBookId), bibleBookId, chapter, token))
        .OrderBy(o => o.HebRefId).ThenBy(o => o.Position).ThenBy(o => o.Id)
        .ToList();

    private static SpeakerWordValueResponse? ToValue(SpeakerValue? value) => value is null
        ? null
        : new SpeakerWordValueResponse
        {
            SpeakerId = value.SpeakerId, Alternatives = value.AlternativeIds.Count == 0 ? null : value.AlternativeIds.ToList(), Origin = value.Origin,
        };
}
