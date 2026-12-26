using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Features.Speakers;

public enum SpeakerTagStatus
{
    Ok,
    BadRequest,
    NotFound,
    Stale,
}

public sealed record SpeakerTagOutcome(SpeakerTagStatus Status, GetSpeakerChapterResponse? Chapter = null, string? Message = null);

/// <summary>Sets and resets own speaker tags for a range of original words (roadmap 0041.6). The role check is the endpoint's.</summary>
public sealed class SpeakerTagService
{
    public const string SetAction = "tags_set";
    public const string ResetAction = "tags_reset";
    private const string StaleMessage = "This passage has been changed meanwhile.";

    private readonly ISpeakerTagRepository _repository;
    private readonly ISpeakerChapterRepository _words;
    private readonly IVerseMappingRepository _originals;
    private readonly ISpeakerChapterReadService _reader;

    public SpeakerTagService(ISpeakerTagRepository repository, ISpeakerChapterRepository words, IVerseMappingRepository originals,
        ISpeakerChapterReadService reader)
    {
        _repository = repository;
        _words = words;
        _originals = originals;
        _reader = reader;
    }

    public async Task<SpeakerTagOutcome> SaveAsync(int userId, SaveSpeakerTagsRequest request, CancellationToken token = default)
    {
        var speakerId = request.Narrator ? null : request.SpeakerId;
        if (speakerId is { } id && !await _repository.SpeakerExistsAsync(id, token))
        {
            return new SpeakerTagOutcome(SpeakerTagStatus.BadRequest, Message: "No speaker with this id.");
        }

        return await WriteAsync(userId, SetAction, request, words => SpeakerTagRules.Set(words, speakerId), request.DryRun, token);
    }

    public Task<SpeakerTagOutcome> ResetAsync(int userId, ResetSpeakerTagsRequest request, CancellationToken token = default) =>
        WriteAsync(userId, ResetAction, request, SpeakerTagRules.Reset, false, token);

    private async Task<SpeakerTagOutcome> WriteAsync(int userId, string action, SpeakerTagRangeRequest request,
        Func<IEnumerable<SpeakerStepValueRow>, List<SpeakerTagChange>> rule, bool dryRun, CancellationToken token)
    {
        var hebrew = RevisionSql.IsHebrew(request.BibleBookId);
        var originals = (await _originals.GetChapterOriginalWordsAsync(hebrew, request.BibleBookId, request.Chapter, token))
            .OrderBy(o => o.HebRefId).ThenBy(o => o.Position).ThenBy(o => o.Id)
            .ToList();

        var (first, end) = Locate(originals, request);
        if (first < 0 || end < 0)
        {
            return new SpeakerTagOutcome(SpeakerTagStatus.NotFound, Message: "The chapter has no such original word.");
        }

        if (end < first)
        {
            return new SpeakerTagOutcome(SpeakerTagStatus.BadRequest, Message: "The range ends before it starts.");
        }

        var chapterIds = originals.Select(o => o.Id).ToList();
        var rangeIds = originals.Skip(first).Take(end - first + 1).Select(o => o.Id).ToHashSet();
        var version = string.IsNullOrEmpty(request.TagVersion) ? null : request.TagVersion;
        var stale = false;
        IReadOnlyList<SpeakerTagChange>? Plan(IReadOnlyList<SpeakerStepValueRow> words)
        {
            stale = SpeakerTagRules.Version(words) != version;
            return stale ? null : rule(words.Where(w => rangeIds.Contains(w.StepWordId)));
        }

        Dictionary<int, SpeakerTagValue?>? preview = null;
        if (dryRun)
        {
            var changes = Plan(await _words.GetStepValuesAsync(hebrew, chapterIds, token));
            preview = changes?.ToDictionary(c => c.StepWordId, c => c.After);
        }
        else
        {
            await _repository.ApplyAsync(new SpeakerTagWrite(hebrew, request.BibleBookId, request.Chapter, userId, action), chapterIds, Plan, token);
        }

        if (stale)
        {
            return new SpeakerTagOutcome(SpeakerTagStatus.Stale, Message: StaleMessage);
        }

        var chapter = await _reader.GetChapterAsync(request.BibleBookId, request.Chapter, request.Level, preview, token);
        return new SpeakerTagOutcome(SpeakerTagStatus.Ok, chapter);
    }

    /// <summary>Indexes of both ends in <paramref name="originals"/> (ordered by verse, position, id); -1 = no such word.</summary>
    public static (int First, int End) Locate(List<ChapterOriginalWordRow> originals, SpeakerTagRangeRequest request) =>
        (IndexOf(originals, request.From!, last: false), IndexOf(originals, request.To!, last: true));

    private static int IndexOf(List<ChapterOriginalWordRow> originals, SpeakerWordAddress address, bool last)
    {
        bool Matches(ChapterOriginalWordRow o) => o.HebRefId % 1000 == address.Verse && o.Position == address.Position;

        if (address.Occurrence is not { } occurrence)
        {
            return last ? originals.FindLastIndex(Matches) : originals.FindIndex(Matches);
        }

        var start = originals.FindIndex(Matches);
        return start >= 0 && start + occurrence < originals.Count && Matches(originals[start + occurrence]) ? start + occurrence : -1;
    }
}
