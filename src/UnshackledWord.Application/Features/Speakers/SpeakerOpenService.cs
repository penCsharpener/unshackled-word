using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Features.Speakers;

/// <summary>The review page "Offen" (roadmap 0041.7): open passages, tags that are not applied, counts of the import report.</summary>
public sealed class SpeakerOpenService
{
    public const int MaxStaleTags = 200;

    private readonly ISpeakerOpenRepository _repository;
    private readonly ISpeakerChapterRepository _speakers;

    public SpeakerOpenService(ISpeakerOpenRepository repository, ISpeakerChapterRepository speakers)
    {
        _repository = repository;
        _speakers = speakers;
    }

    public async Task<OpenSpeakersResponse> GetAsync(GetOpenSpeakersRequest request, CancellationToken token = default)
    {
        var passages = Passages(await _repository.GetOpenWordsAsync(request.BibleBookId, token));
        var stale = Stale(await _repository.GetTagsAsync(request.BibleBookId, token));
        var response = new OpenSpeakersResponse
        {
            Passages = passages.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToList(),
            Total = passages.Count,
            Page = request.Page,
            PageSize = request.PageSize,
            StaleTags = stale.Take(MaxStaleTags).ToList(),
            StaleTagCount = stale.Count,
            Report = (await _repository.GetReportAsync(token)).ToList(),
        };

        var ids = response.Passages.SelectMany(p => p.Candidates)
            .Concat(response.StaleTags.Where(t => t.SpeakerId is not null).Select(t => t.SpeakerId!.Value))
            .Distinct()
            .ToList();
        if (ids.Count > 0)
        {
            response.Speakers = (await _speakers.GetSpeakersAsync(ids, token))
                .Select(s => new SpeakerResponse { Id = s.Id, Key = s.Key, NameDe = s.NameDe, NameEn = s.NameEn, ColorRank = s.ColorRank })
                .ToList();
        }

        return response;
    }

    /// <summary>Joins the words (in Bible order) of the same or the next verse of a chapter.</summary>
    public static List<OpenSpeakerPassageResponse> Passages(IEnumerable<OpenSpeakerWordRow> words)
    {
        var passages = new List<OpenSpeakerPassageResponse>();
        OpenSpeakerPassageResponse? open = null;
        foreach (var word in words)
        {
            var chapter = word.HebRefId / 1000 % 1000;
            var verse = word.HebRefId % 1000;
            if (open is null || open.BibleBookId != word.BibleBookId || open.Chapter != chapter || verse > open.ToVerse + 1)
            {
                open = new OpenSpeakerPassageResponse { BibleBookId = word.BibleBookId, Chapter = chapter, FromVerse = verse, ToVerse = verse };
                passages.Add(open);
            }

            open.ToVerse = verse;
            open.Words++;
            foreach (var id in word.AltSpeakerIds ?? [])
            {
                if (!open.Candidates.Contains(id))
                {
                    open.Candidates.Add(id);
                }
            }
        }

        return passages;
    }

    /// <summary>The tags whose word is gone or has another hash.</summary>
    public static List<StaleSpeakerTagResponse> Stale(IEnumerable<SpeakerTagCheckRow> tags) =>
        tags.Where(t => t.Text is null || SourceKey.Hash(t.Text) != t.WordHash)
            .Select(t => new StaleSpeakerTagResponse
            {
                BibleBookId = t.HebRefId / 1_000_000,
                Chapter = t.HebRefId / 1000 % 1000,
                Verse = t.HebRefId % 1000,
                Position = t.Position,
                Occurrence = t.Occurrence,
                Problem = t.Text is null ? "gone" : "changed",
                SpeakerId = t.SpeakerId,
                UpdatedAt = new DateTimeOffset(DateTime.SpecifyKind(t.UpdatedAt, DateTimeKind.Utc)),
            })
            .ToList();
}
