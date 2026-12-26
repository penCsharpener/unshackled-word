using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Features.Speakers;

public interface ISpeakerChapterReadService
{
    /// <summary>Null when the book is not one of the 66 books of the Old and New Testament.</summary>
    /// <param name="preview">Changes of own tags that are shown as if they were stored, keyed by STEP word id (null = no tag).</param>
    Task<GetSpeakerChapterResponse?> GetChapterAsync(int bibleBookId, int chapter, int level,
        IReadOnlyDictionary<int, SpeakerTagValue?>? preview = null, CancellationToken token = default);
}

/// <summary>Who speaks in one Elberfelder chapter, for the German words of a level and for the original words (roadmap 0041.4).</summary>
public sealed class SpeakerChapterReadService : ISpeakerChapterReadService
{
    public const string SourceOrigin = "source";
    public const string FilledOrigin = "filled";
    public const string OwnOrigin = "own";

    private readonly ISpeakerChapterRepository _repository;
    private readonly IVerseMappingRepository _originals;

    public SpeakerChapterReadService(ISpeakerChapterRepository repository, IVerseMappingRepository originals)
    {
        _repository = repository;
        _originals = originals;
    }

    public async Task<GetSpeakerChapterResponse?> GetChapterAsync(int bibleBookId, int chapter, int level,
        IReadOnlyDictionary<int, SpeakerTagValue?>? preview = null, CancellationToken token = default)
    {
        if (bibleBookId is < 1 or > 66)
        {
            return null;
        }

        var hebrew = RevisionSql.IsHebrew(bibleBookId);
        var germanRows = await _repository.GetGermanRowsAsync(bibleBookId, chapter, level, token);
        // the same query as chapterOriginals, so verses and positions are those of the original panel
        var originals = await _originals.GetChapterOriginalWordsAsync(hebrew, bibleBookId, chapter, token);

        var stepIds = originals.Select(o => o.Id).Concat(germanRows.Where(r => r.StepWordId is not null).Select(r => r.StepWordId!.Value)).Distinct().ToArray();
        var steps = (await _repository.GetStepValuesAsync(hebrew, stepIds, token)).ToDictionary(r => r.StepWordId);
        var values = steps.Values.ToDictionary(r => r.StepWordId, r => ValueOf(r, preview));

        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);
        var german = ToRanges(GermanWords(germanRows, steps, values).Where(w => w.HebRefId >= from && w.HebRefId <= to));
        var original = ToRanges(OriginalWords(originals, values));

        // the version is that of the stored tags, also in a preview, so that the client can send it with the save
        var version = SpeakerTagRules.Version(originals.Select(o => o.Id).Where(steps.ContainsKey).Select(id => steps[id]));
        var shared = SharedWords(originals, values);
        var response = new GetSpeakerChapterResponse
        {
            BibleBookId = bibleBookId, Chapter = chapter, German = german, Original = original, OriginalShared = shared.Count == 0 ? null : shared,
            TagVersion = version,
        };
        var ids = german.Concat(original).Select(r => r.SpeakerId)
            .Concat(shared.Select(w => w.SpeakerId))
            .Concat(german.Concat(original).SelectMany(r => r.Alternatives ?? []))
            .Concat(shared.SelectMany(w => w.Alternatives ?? []))
            .Distinct()
            .ToList();
        if (ids.Count > 0)
        {
            var speakers = (await _repository.GetSpeakersAsync(ids, token)).ToDictionary(s => s.Id);
            response.Speakers = ids.Where(speakers.ContainsKey).Select(id => speakers[id])
                .Select(s => new SpeakerResponse { Id = s.Id, Key = s.Key, NameDe = s.NameDe, NameEn = s.NameEn, ColorRank = s.ColorRank })
                .ToList();
        }

        return response;
    }

    /// <summary>What a word shows, with the changes of <paramref name="preview"/> applied.</summary>
    public static SpeakerValue? ValueOf(SpeakerStepValueRow row, IReadOnlyDictionary<int, SpeakerTagValue?>? preview = null) => ToValue(Previewed(row, preview));

    private static SpeakerStepValueRow Previewed(SpeakerStepValueRow row, IReadOnlyDictionary<int, SpeakerTagValue?>? preview) =>
        preview is null || !preview.TryGetValue(row.StepWordId, out var tag)
            ? row
            : row with { HasTag = tag is not null, TagSpeakerId = tag?.SpeakerId, TagWordHash = tag?.WordHash };

    /// <summary>A confirmed own tag replaces the source, unless its word changed with a STEP import.</summary>
    private static SpeakerValue? ToValue(SpeakerStepValueRow row)
    {
        if (row.HasTag && row.TagWordHash == SourceKey.Hash(row.Text))
        {
            return row.TagSpeakerId is { } speaker ? new SpeakerValue(speaker, [], OwnOrigin) : null;
        }

        return row.Origin is null
            ? null
            : new SpeakerValue(row.SpeakerId, row.AltSpeakerIds ?? [], row.Origin == SpeakerOrigins.Verse ? FilledOrigin : SourceOrigin);
    }

    private static IEnumerable<(int HebRefId, int Position, SpeakerValue? Value)> GermanWords(IReadOnlyList<SpeakerGermanRow> rows,
        IReadOnlyDictionary<int, SpeakerStepValueRow> steps, IReadOnlyDictionary<int, SpeakerValue?> values)
    {
        var verses = rows.GroupBy(r => r.HebRefId)
            .OrderBy(v => v.Key)
            .Select(v => new SpeakerGermanVerse(v.Key, v.GroupBy(r => r.Position).OrderBy(w => w.Key).Select(w => ToGermanWord(w.Key, w.ToList(), steps, values)).ToList()))
            .ToList();
        var resolved = SpeakerTextResolver.Resolve(verses);
        return verses.SelectMany(v => v.Words.Select(w => (v.HebRefId, w.Position, resolved.GetValueOrDefault(new SpeakerWordKey(v.HebRefId, w.Position)))));
    }

    private static SpeakerGermanWord ToGermanWord(int position, IReadOnlyList<SpeakerGermanRow> edges,
        IReadOnlyDictionary<int, SpeakerStepValueRow> steps, IReadOnlyDictionary<int, SpeakerValue?> values)
    {
        var parent = edges.FirstOrDefault(e => e.IsAddedWord && e.ParentHebRefId is not null && e.ParentPosition is not null);
        var originals = OriginalsOf(edges.Where(e => !e.IsAddedWord), steps, values);
        if (originals.Count == 0 && parent is null)
        {
            // an added word without parent may still name the original word it was added for
            originals = OriginalsOf(edges, steps, values);
        }

        return new SpeakerGermanWord(position, originals, parent is null ? null : new SpeakerWordKey(parent.ParentHebRefId!.Value, parent.ParentPosition!.Value));
    }

    /// <summary>The values of the original words the edges name, in the order of the original.</summary>
    private static List<SpeakerValue?> OriginalsOf(IEnumerable<SpeakerGermanRow> edges,
        IReadOnlyDictionary<int, SpeakerStepValueRow> steps, IReadOnlyDictionary<int, SpeakerValue?> values) =>
        edges
            .Where(e => e.StepWordId is { } id && steps.ContainsKey(id))
            .Select(e => steps[e.StepWordId!.Value])
            .DistinctBy(s => s.StepWordId)
            .OrderBy(s => s.LxxRefId).ThenBy(s => s.Position).ThenBy(s => s.StepWordId)
            .Select(s => values[s.StepWordId])
            .ToList();

    /// <summary>
    /// One entry per verse and position, the address the client has. Where STEP has two words at one position (two Hebrew verses in one English
    /// verse), they get a speaker only if both have the same one.
    /// </summary>
    private static IEnumerable<(int HebRefId, int Position, SpeakerValue? Value)> OriginalWords(IReadOnlyList<ChapterOriginalWordRow> originals,
        IReadOnlyDictionary<int, SpeakerValue?> values) =>
        originals.GroupBy(o => (o.HebRefId, o.Position))
            .OrderBy(g => g.Key.HebRefId).ThenBy(g => g.Key.Position)
            .Select(g =>
            {
                var found = g.Select(o => values.GetValueOrDefault(o.Id)).ToList();
                var agreed = Agree(found) ? found[0] : null;
                return (g.Key.HebRefId, g.Key.Position, agreed);
            });

    private static bool Agree(IReadOnlyList<SpeakerValue?> values) => values.All(v => v?.SpeakerId == values[0]?.SpeakerId);

    /// <summary>The words of the positions without a range because their words differ; occurrence counts by id, as the writes do.</summary>
    private static List<SpeakerSharedWordResponse> SharedWords(IReadOnlyList<ChapterOriginalWordRow> originals, IReadOnlyDictionary<int, SpeakerValue?> values) =>
        originals.GroupBy(o => (o.HebRefId, o.Position))
            .OrderBy(g => g.Key.HebRefId).ThenBy(g => g.Key.Position)
            .Select(g => g.OrderBy(o => o.Id).Select(o => (Word: o, Value: values.GetValueOrDefault(o.Id))).ToList())
            .Where(words => !Agree(words.Select(w => w.Value).ToList()))
            .SelectMany(words => words.Select((w, occurrence) => (w.Word, w.Value, Occurrence: occurrence)))
            .Where(w => w.Value?.SpeakerId is not null)
            .Select(w => new SpeakerSharedWordResponse
            {
                Verse = w.Word.HebRefId % 1000,
                Position = w.Word.Position,
                Occurrence = w.Occurrence,
                SpeakerId = w.Value!.SpeakerId!.Value,
                Alternatives = w.Value.AlternativeIds.Count == 0 ? null : w.Value.AlternativeIds.ToList(),
                Origin = w.Value.Origin,
            })
            .ToList();

    /// <summary>Joins consecutive words of a verse with the same speaker, alternatives and origin. The words come in text order.</summary>
    private static List<SpeakerRangeResponse> ToRanges(IEnumerable<(int HebRefId, int Position, SpeakerValue? Value)> words)
    {
        var ranges = new List<SpeakerRangeResponse>();
        SpeakerRangeResponse? open = null;
        var openRefId = 0;
        foreach (var (hebRefId, position, value) in words)
        {
            if (value?.SpeakerId is not { } speaker)
            {
                open = null;
                continue;
            }

            if (open is not null && openRefId == hebRefId && open.SpeakerId == speaker && open.Origin == value.Origin
                && (open.Alternatives ?? []).SequenceEqual(value.AlternativeIds))
            {
                open.To = position;
                continue;
            }

            open = new SpeakerRangeResponse
            {
                Verse = hebRefId % 1000,
                From = position,
                To = position,
                SpeakerId = speaker,
                Alternatives = value.AlternativeIds.Count == 0 ? null : value.AlternativeIds.ToList(),
                Origin = value.Origin,
            };
            openRefId = hebRefId;
            ranges.Add(open);
        }

        return ranges;
    }
}
