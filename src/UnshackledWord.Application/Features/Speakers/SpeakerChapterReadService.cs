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

    /// <summary>
    /// The same chapter word by word, for the consistency report (roadmap 0041.5g): every German word with what it shows and what the original words
    /// it is linked to show, and every original word of the chapter. Books 1..66.
    /// </summary>
    Task<SpeakerChapterWords> GetWordsAsync(int bibleBookId, int chapter, int level, CancellationToken token = default);
}

/// <summary>An original word and what it shows.</summary>
public sealed record SpeakerOriginalWord(int StepWordId, int HebRefId, string Text, SpeakerValue? Value);

/// <summary>A German word, what it shows and the original words any of its mapping rows names, in the order of the original.</summary>
public sealed record SpeakerGermanDetail(int HebRefId, int Position, string Text, SpeakerValue? Value, IReadOnlyList<SpeakerOriginalWord> Linked);

/// <param name="Originals">The words of <c>chapterOriginals</c> by STEP word id.</param>
public sealed record SpeakerChapterWords(IReadOnlyList<SpeakerGermanDetail> German, IReadOnlyDictionary<int, SpeakerOriginalWord> Originals);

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

        var (germanRows, originals, steps) = await LoadAsync(bibleBookId, chapter, level, token);
        var values = steps.Values.ToDictionary(r => r.StepWordId, r => ValueOf(r, preview));

        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);
        var german = ToRanges(GermanWords(germanRows, originals, steps, values).Where(w => w.HebRefId >= from && w.HebRefId <= to));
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

    public async Task<SpeakerChapterWords> GetWordsAsync(int bibleBookId, int chapter, int level, CancellationToken token = default)
    {
        var (germanRows, originals, steps) = await LoadAsync(bibleBookId, chapter, level, token);
        var values = steps.Values.ToDictionary(r => r.StepWordId, r => ValueOf(r));
        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);

        var shown = GermanWords(germanRows, originals, steps, values).ToDictionary(w => (w.HebRefId, w.Position), w => w.Value);
        var german = germanRows
            .Where(r => r.HebRefId >= from && r.HebRefId <= to)
            .GroupBy(r => (r.HebRefId, r.Position))
            .OrderBy(g => g.Key.HebRefId).ThenBy(g => g.Key.Position)
            .Select(g => new SpeakerGermanDetail(g.Key.HebRefId, g.Key.Position, g.First().Text, shown.GetValueOrDefault(g.Key),
                g.Where(e => e.StepWordId is { } id && steps.ContainsKey(id))
                    .Select(e => steps[e.StepWordId!.Value])
                    .DistinctBy(s => s.StepWordId)
                    .OrderBy(s => s.LxxRefId).ThenBy(s => s.Position).ThenBy(s => s.StepWordId)
                    .Select(s => new SpeakerOriginalWord(s.StepWordId, g.Key.HebRefId, s.Text, values[s.StepWordId]))
                    .ToList()))
            .ToList();

        return new SpeakerChapterWords(german, originals.DistinctBy(o => o.Id).ToDictionary(o => o.Id,
            o => new SpeakerOriginalWord(o.Id, o.HebRefId, steps.GetValueOrDefault(o.Id)?.Text ?? string.Empty, values.GetValueOrDefault(o.Id))));
    }

    private async Task<(IReadOnlyList<SpeakerGermanRow> German, IReadOnlyList<ChapterOriginalWordRow> Originals, Dictionary<int, SpeakerStepValueRow> Steps)>
        LoadAsync(int bibleBookId, int chapter, int level, CancellationToken token)
    {
        var hebrew = RevisionSql.IsHebrew(bibleBookId);
        var germanRows = await _repository.GetGermanRowsAsync(bibleBookId, chapter, level, token);
        // the same query as chapterOriginals, so verses and positions are those of the original panel
        var originals = await _originals.GetChapterOriginalWordsAsync(hebrew, bibleBookId, chapter, token);

        var stepIds = originals.Select(o => o.Id).Concat(germanRows.Where(r => r.StepWordId is not null).Select(r => r.StepWordId!.Value)).Distinct().ToArray();
        var steps = (await _repository.GetStepValuesAsync(hebrew, stepIds, token)).ToDictionary(r => r.StepWordId);
        return (germanRows, originals.ToList(), steps);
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
        IReadOnlyList<ChapterOriginalWordRow> originals, IReadOnlyDictionary<int, SpeakerStepValueRow> steps, IReadOnlyDictionary<int, SpeakerValue?> values)
    {
        var verseOf = originals.DistinctBy(o => o.Id).ToDictionary(o => o.Id, o => o.HebRefId);
        var shownWords = rows.Select(r => new SpeakerWordKey(r.HebRefId, r.Position)).ToHashSet();
        var verses = rows.GroupBy(r => r.HebRefId)
            .OrderBy(v => v.Key)
            .Select(v => new SpeakerGermanVerse(v.Key, v.GroupBy(r => r.Position).OrderBy(w => w.Key)
                .Select(w => ToGermanWord(new SpeakerWordKey(v.Key, w.Key), w.ToList(), shownWords, verseOf, steps, values))
                .ToList()))
            .ToList();
        var resolved = SpeakerTextResolver.Resolve(verses);
        return verses.SelectMany(v => v.Words.Select(w => (v.HebRefId, w.Position, resolved.GetValueOrDefault(new SpeakerWordKey(v.HebRefId, w.Position)))));
    }

    private static SpeakerGermanWord ToGermanWord(SpeakerWordKey key, IReadOnlyList<SpeakerGermanRow> edges, IReadOnlySet<SpeakerWordKey> shownWords,
        IReadOnlyDictionary<int, int> verseOf, IReadOnlyDictionary<int, SpeakerStepValueRow> steps, IReadOnlyDictionary<int, SpeakerValue?> values)
    {
        // a parent that is none of the loaded words (a broken mapping row) counts as none
        var parent = edges
            .Where(e => e.IsAddedWord && e.ParentHebRefId is not null && e.ParentPosition is not null)
            .Select(e => (SpeakerWordKey?)new SpeakerWordKey(e.ParentHebRefId!.Value, e.ParentPosition!.Value))
            .FirstOrDefault(p => shownWords.Contains(p!.Value));
        // Links to words of the German word's own verse count alone: a mapping row that points into another verse gives its speaker only to a word
        // without any of them
        bool Own(SpeakerGermanRow edge) => edge.StepWordId is { } id && verseOf.GetValueOrDefault(id) == key.HebRefId;
        if (edges.Any(Own))
        {
            edges = edges.Where(Own).ToList();
        }

        var originals = OriginalsOf(edges.Where(e => !e.IsAddedWord), steps, values);
        if (originals.Count == 0 && parent is null)
        {
            // an added word without parent may still name the original word it was added for
            originals = OriginalsOf(edges, steps, values);
        }

        return new SpeakerGermanWord(key.Position, originals, parent);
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
