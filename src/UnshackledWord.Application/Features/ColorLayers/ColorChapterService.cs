using UnshackledWord.Application.Repositories;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>
/// What a write of a reader tag did. With Ok, <see cref="Chapter"/> is the chapter afterwards. <see cref="Error"/> is set when the request itself does
/// not fit the text (then <see cref="Status"/> is irrelevant).
/// </summary>
public sealed record ColorSpanResult(ColorWriteStatus Status, ColorChapterResponse? Chapter = null, string? Error = null);

/// <summary>Reads and writes the colour tags of a chapter (roadmap 0044.4). All projection is in <see cref="ColorTagResolver"/>.</summary>
public sealed class ColorChapterService
{
    public const string NoCounterpart = "These words have no counterpart in the original text.";
    public const string UnknownWord = "A selected position is no word of this chapter at this level.";

    private readonly IColorLayerRepository _layers;
    private readonly IColorSpanRepository _spans;
    private readonly ISpeakerChapterRepository _words;
    private readonly IVerseMappingRepository _originals;
    private readonly IColorBulkTagRepository? _rules;

    /// <param name="rules">Null = only reader tags are resolved (checks that are about them alone).</param>
    public ColorChapterService(IColorLayerRepository layers, IColorSpanRepository spans, ISpeakerChapterRepository words,
        IVerseMappingRepository originals, IColorBulkTagRepository? rules = null)
    {
        _rules = rules;
        _layers = layers;
        _spans = spans;
        _words = words;
        _originals = originals;
    }

    /// <summary>A STEP word of the chapter with the key a tag stores.</summary>
    private sealed record Source(int Id, int HebRefId, int Position, ColorSpanWordRow Key);

    private sealed record Chapter(IReadOnlyList<ColorGermanWord> Shown, IReadOnlySet<int> Linked, IReadOnlyList<Source> Originals,
        IReadOnlyList<SpeakerGermanRow> ShownRows);

    /// <summary>Null when there is no such book or layer, or the viewer may not see the layer.</summary>
    public async Task<ColorChapterResponse?> GetAsync(ColorLayerViewer viewer, int layerId, int bibleBookId, int chapter, int level,
        CancellationToken token = default)
    {
        if (bibleBookId is < 1 or > 66 || (await _layers.ListAsync(viewer, layerId, token)).SingleOrDefault() is not { } layer)
        {
            return null;
        }

        var response = new ColorChapterResponse { LayerId = layerId, UpdatedAt = layer.UpdatedAt, Hidden = layer.HiddenAt is not null };
        var spans = await _spans.ListAsync(layerId, bibleBookId, chapter, token);
        var rules = _rules is null ? [] : await _rules.ListAsync(layerId, token);
        if (spans.Count == 0 && rules.Count == 0)
        {
            return response;
        }

        var text = await LoadAsync(bibleBookId, chapter, level, token);
        // corrections are checked against the words of the unrevised text
        var baseHashes = await BaseHashesAsync(text, bibleBookId, chapter, level, token);
        var order = text.Originals.Select(o => o.Id).ToList();

        foreach (var span in spans)
        {
            var (set, german) = Resolve(span, text, baseHashes);
            var original = ColorTagResolver.Original(order, text.Linked, set);
            if (german.Count == 0 && original.Count == 0)
            {
                continue;
            }

            var (ranges, shared) = OriginalRanges(text.Originals, original);
            response.Tags.Add(new ColorTagResponse
            {
                Id = FormattableString.Invariant($"s{span.Id}"),
                StyleId = span.StyleId,
                German = Ranges(text.Shown.Select(w => (w.Key.HebRefId, w.Key.Position, german.Contains(w.Key)))),
                Original = ranges,
                OriginalShared = shared.Count == 0 ? null : shared,
            });
        }

        if (rules.Count > 0)
        {
            await AddRuleTagsAsync(response, rules, text, bibleBookId, chapter, token);
        }

        return response;
    }

    /// <summary>The source words of a tag that still match, and the German words it colours in this text.</summary>
    private static (HashSet<int> Source, IReadOnlySet<SpeakerWordKey> German) Resolve(ColorSpanRecord span, Chapter text,
        IReadOnlyDictionary<SpeakerWordKey, string> baseHashes)
    {
        var sources = text.Originals.ToDictionary(o => (o.Key.LxxRefId, o.Key.Position, o.Key.Occurrence));
        // a word that changed with an import no longer matches its hash and is not applied
        var set = span.Words
            .Select(w => sources.TryGetValue((w.LxxRefId, w.Position, w.Occurrence), out var found) && found.Key.WordHash == w.WordHash
                ? found.Id
                : (int?)null)
            .OfType<int>()
            .ToHashSet();
        var corrections = span.German
            .Where(g => baseHashes.GetValueOrDefault(new SpeakerWordKey(g.HebRefId, g.PositionInVerse)) == g.WordHash)
            .ToDictionary(g => new SpeakerWordKey(g.HebRefId, g.PositionInVerse), g => g.Added);

        return (set, ColorTagResolver.German(text.Shown, set, corrections));
    }

    private async Task<IReadOnlyDictionary<SpeakerWordKey, string>> BaseHashesAsync(Chapter text, int bibleBookId, int chapter, int level,
        CancellationToken token)
    {
        var rows = level == RevisionSql.BaseOnlyLevel ? text.ShownRows : await RowsAsync(bibleBookId, chapter, RevisionSql.BaseOnlyLevel, token);

        return rows.DistinctBy(r => (r.HebRefId, r.Position)).ToDictionary(r => new SpeakerWordKey(r.HebRefId, r.Position), r => SourceKey.Hash(r.Text));
    }

    /// <summary>
    /// One page of the reader tags of a layer, ordered by book, chapter and first word, with what no longer matches the text. Null when there is no such
    /// layer or the viewer may not see it.
    /// </summary>
    public async Task<ColorSpanListResponse?> ListSpansAsync(ColorLayerViewer viewer, ListColorSpansRequest request, CancellationToken token = default)
    {
        if ((await _layers.ListAsync(viewer, request.Id, token)).SingleOrDefault() is not { } layer)
        {
            return null;
        }

        var spans = (await _spans.ListLayerAsync(request.Id, token))
            .OrderBy(s => s.BibleBookId).ThenBy(s => s.Chapter)
            .ThenBy(s => s.Words.Select(w => (w.LxxRefId, w.Position, w.Occurrence)).DefaultIfEmpty().Min())
            .ThenBy(s => s.Id)
            .ToList();
        var response = new ColorSpanListResponse
        {
            LayerId = request.Id,
            UpdatedAt = layer.UpdatedAt,
            Total = spans.Count,
            Page = request.Page,
            PageSize = ColorSpanListResponse.ItemsPerPage,
        };
        await AddStaleAsync(response, spans, token);
        var stale = response.Stale.Where(s => s.SpanId is not null).Select(s => s.SpanId!.Value).ToHashSet();

        foreach (var group in spans.Skip((request.Page - 1) * response.PageSize).Take(response.PageSize).GroupBy(s => (s.BibleBookId, s.Chapter)))
        {
            var (bibleBookId, chapter) = group.Key;
            var text = await LoadAsync(bibleBookId, chapter, request.Level, token);
            var baseHashes = await BaseHashesAsync(text, bibleBookId, chapter, request.Level, token);
            var words = text.ShownRows.DistinctBy(r => (r.HebRefId, r.Position))
                .ToDictionary(r => new SpeakerWordKey(r.HebRefId, r.Position), r => r.Text);
            foreach (var span in group)
            {
                var (_, german) = Resolve(span, text, baseHashes);
                var ranges = Ranges(text.Shown.Select(w => (w.Key.HebRefId, w.Key.Position, german.Contains(w.Key))));
                response.Items.Add(new ColorSpanItemResponse
                {
                    SpanId = span.Id,
                    StyleId = span.StyleId,
                    BibleBookId = bibleBookId,
                    Chapter = chapter,
                    German = ranges,
                    // the words of the tag as shown; an ellipsis where they do not follow each other
                    Text = string.Join(" … ", ranges.Select(r => string.Join(' ', Enumerable.Range(r.From, r.To - r.From + 1)
                        .Select(position => words.GetValueOrDefault(new SpeakerWordKey(RevisionSql.HebRefId(bibleBookId, chapter, r.Verse), position)))
                        .OfType<string>()))),
                    Stale = stale.Contains(span.Id),
                });
            }
        }

        return response;
    }

    /// <summary>Counts and lists the tags and exceptions with a word whose hash no longer matches, over the whole layer.</summary>
    private async Task AddStaleAsync(ColorSpanListResponse response, IReadOnlyList<ColorSpanRecord> spans, CancellationToken token)
    {
        if (_rules is null)
        {
            return;
        }

        var exceptions = (await _rules.ListAsync(response.LayerId, token)).SelectMany(r => r.Exceptions).ToList();
        var sources = new Dictionary<(bool Hebrew, int LxxRefId, int Position, short Occurrence), string>();
        var verses = new Dictionary<(bool Hebrew, int LxxRefId), int>();
        foreach (var testament in spans.SelectMany(s => s.Words.Select(w => (Hebrew: RevisionSql.IsHebrew(s.BibleBookId), w.LxxRefId)))
                     .Concat(exceptions.Select(e => (Hebrew: RevisionSql.IsHebrew(e.LxxRefId / 1_000_000), e.LxxRefId)))
                     .Distinct()
                     .GroupBy(x => x.Hebrew, x => x.LxxRefId))
        {
            foreach (var word in await _rules.GetSourceWordsOfVersesAsync(testament.Key, testament.ToList(), token))
            {
                sources[(testament.Key, word.LxxRefId, word.Position, word.Occurrence)] = SourceKey.Hash(word.Text);
                if (word.HebRefId > 0)
                {
                    verses[(testament.Key, word.LxxRefId)] = word.HebRefId;
                }
            }
        }

        var corrected = spans.SelectMany(s => s.German.Select(g => g.HebRefId)).Distinct().ToList();
        var german = corrected.Count == 0
            ? []
            : (await _rules.GetGermanWordsAsync(corrected, token)).ToDictionary(w => new SpeakerWordKey(w.HebRefId, w.Position), w => SourceKey.Hash(w.Text));

        bool Matches(int bibleBookId, int lxxRefId, int position, short occurrence, string hash) =>
            sources.GetValueOrDefault((RevisionSql.IsHebrew(bibleBookId), lxxRefId, position, occurrence)) == hash;

        // the verse as the reader counts it; a verse STEP no longer has keeps its own number
        int ShownVerse(int lxxRefId) => verses.GetValueOrDefault((RevisionSql.IsHebrew(lxxRefId / 1_000_000), lxxRefId), lxxRefId);

        var staleSpans = spans
            .Where(s => s.Words.Any(w => !Matches(s.BibleBookId, w.LxxRefId, w.Position, w.Occurrence, w.WordHash))
                        || s.German.Any(g => german.GetValueOrDefault(new SpeakerWordKey(g.HebRefId, g.PositionInVerse)) != g.WordHash))
            .ToList();
        var staleExceptions = exceptions.Where(e => !Matches(e.LxxRefId / 1_000_000, e.LxxRefId, e.Position, e.Occurrence, e.WordHash)).ToList();

        response.StaleSpans = staleSpans.Count;
        response.StaleExceptions = staleExceptions.Count;
        response.Stale = staleSpans
            .Select(s => new ColorStaleResponse
            {
                SpanId = s.Id,
                BibleBookId = s.BibleBookId,
                Chapter = s.Chapter,
                Verse = s.Words.Count == 0 ? null : s.Words.Min(w => ShownVerse(w.LxxRefId)) % 1000,
            })
            .Concat(staleExceptions.Select(e => new ColorStaleResponse
            {
                BulkTagId = e.BulkTagId,
                BibleBookId = e.LxxRefId / 1_000_000,
                Chapter = ShownVerse(e.LxxRefId) / 1000 % 1000,
                Verse = ShownVerse(e.LxxRefId) % 1000,
            }))
            .ToList();
    }

    /// <summary>The source words of the chapter with what the rules need, and the German words each of them would colour.</summary>
    private async Task<(bool Hebrew, IReadOnlyList<ColorSourceWordRow> Sources, IReadOnlyDictionary<int, IReadOnlyList<ColorGermanWord>> German)> RuleSourcesAsync(
        Chapter text, int bibleBookId, int chapter, CancellationToken token)
    {
        var hebrew = RevisionSql.IsHebrew(bibleBookId);
        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);
        var words = (await _rules!.GetSourceWordsByIdAsync(hebrew, text.Originals.Select(o => o.Id).ToList(), token))
            .ToDictionary(w => w.StepWordId);
        var sources = text.Originals.Where(o => words.ContainsKey(o.Id)).Select(o => words[o.Id]).ToList();
        var stts = (await _rules!.GetMorphologyAsync(from, to, token)).ToDictionary(m => new SpeakerWordKey(m.HebRefId, m.Position), m => m.Stts);

        var linked = text.Shown.Where(w => !w.Added)
            .SelectMany(w => w.Links.Select(id => (Id: id, Word: w)))
            .ToLookup(x => x.Id, x => x.Word);
        var german = sources.ToDictionary(s => s.StepWordId, s => ColorRuleMatcher.ContentWords(linked[s.StepWordId].ToList(),
            w => w.BasePosition is { } position ? stts.GetValueOrDefault(new SpeakerWordKey(w.Key.HebRefId, position)) : null));

        return (hebrew, sources, german);
    }

    /// <summary>
    /// The occurrences of one rule that colour the shown German word, i.e. what leaving out "only here" has to except. Null when there is no such book,
    /// layer or rule, or the viewer may not see the layer.
    /// </summary>
    public async Task<ColorRuleWordResponse?> RuleWordAsync(ColorLayerViewer viewer, GetColorRuleWordRequest request, CancellationToken token = default)
    {
        if (_rules is null || request.BibleBookId is < 1 or > 66 || (await _layers.ListAsync(viewer, request.Id, token)).Count == 0
            || (await _rules.ListAsync(request.Id, token)).SingleOrDefault(r => r.Id == request.TagId) is not { } rule)
        {
            return null;
        }

        var text = await LoadAsync(request.BibleBookId, request.Chapter, request.Level, token);
        var (hebrew, sources, german) = await RuleSourcesAsync(text, request.BibleBookId, request.Chapter, token);
        var response = new ColorRuleWordResponse();
        response.Occurrences.AddRange(ColorRuleEvaluator.Occurrences(hebrew, rule.Definition, rule.Exceptions, sources)
            .Where(o => !o.Excluded && german.GetValueOrDefault(o.Word.StepWordId, [])
                .Any(w => w.Key.HebRefId % 1000 == request.Verse && w.Key.Position == request.Position))
            .Select(o => new ColorOccurrenceResponse { LxxRefId = o.Word.LxxRefId, Position = o.Word.Position, Occurrence = o.Word.Occurrence }));

        return response;
    }

    /// <summary>
    /// Resolves the rules on the source words of the chapter (04-model.md "Bulk tags"). First the hits by Strong's number of all rules, then those by
    /// word class, each in the order of the rules. Every source word is a run of its own: ranges are not joined over source words.
    /// </summary>
    private async Task AddRuleTagsAsync(ColorChapterResponse response, IReadOnlyList<ColorBulkTagRecord> rules, Chapter text, int bibleBookId,
        int chapter, CancellationToken token)
    {
        var (hebrew, sources, german) = await RuleSourcesAsync(text, bibleBookId, chapter, token);
        var positions = text.Originals.GroupBy(o => (o.HebRefId, o.Position))
            .Select(g => (g.Key, Ids: g.OrderBy(o => o.Id).Select(o => o.Id).ToList()))
            .OrderBy(g => g.Key.HebRefId).ThenBy(g => g.Key.Position)
            .ToList();

        var byKey = new List<ColorTagResponse>();
        var byClass = new List<ColorTagResponse>();
        foreach (var rule in rules)
        {
            var hits = ColorRuleEvaluator.Occurrences(hebrew, rule.Definition, rule.Exceptions, sources)
                .Where(o => !o.Excluded)
                .ToLookup(o => o.Hit, o => o.Word.StepWordId);
            foreach (var kind in hits)
            {
                var tag = RuleTag(rule, kind.ToHashSet(), german, positions);
                if (kind.Key == ColorRuleHit.ByKey)
                {
                    byKey.Add(tag);
                }
                else
                {
                    tag.ByClass = true;
                    byClass.Add(tag);
                }
            }
        }

        response.Tags.AddRange(byKey);
        response.Tags.AddRange(byClass);
    }

    private static ColorTagResponse RuleTag(ColorBulkTagRecord rule, IReadOnlySet<int> hits, IReadOnlyDictionary<int, IReadOnlyList<ColorGermanWord>> german,
        IReadOnlyList<((int HebRefId, int Position) Key, List<int> Ids)> positions)
    {
        var tag = new ColorTagResponse { Id = FormattableString.Invariant($"b{rule.Id}"), StyleId = rule.StyleId };
        var shared = new List<ColorSharedWordResponse>();
        var done = new HashSet<SpeakerWordKey>();
        foreach (var (key, ids) in positions)
        {
            if (!ids.Any(hits.Contains))
            {
                continue;
            }

            if (ids.All(hits.Contains))
            {
                tag.Original.Add(new ColorRangeResponse { Verse = key.HebRefId % 1000, From = key.Position, To = key.Position });
            }
            else
            {
                shared.AddRange(ids.Select((id, occurrence) => (id, occurrence))
                    .Where(x => hits.Contains(x.id))
                    .Select(x => new ColorSharedWordResponse { Verse = key.HebRefId % 1000, Position = key.Position, Occurrence = x.occurrence }));
            }

            foreach (var id in ids.Where(hits.Contains))
            {
                var coloured = german.GetValueOrDefault(id, []).Where(w => done.Add(w.Key)).OrderBy(w => w.Key.HebRefId).ThenBy(w => w.Key.Position);
                tag.German.AddRange(Ranges(Gaps(coloured)));
            }
        }

        tag.German = tag.German.OrderBy(r => r.Verse).ThenBy(r => r.From).ToList();
        tag.OriginalShared = shared.Count == 0 ? null : shared;

        return tag;
    }

    /// <summary>The words as <see cref="Ranges"/> wants them: with an uncoloured entry wherever positions are not next to each other.</summary>
    private static IEnumerable<(int HebRefId, int Position, bool Coloured)> Gaps(IEnumerable<ColorGermanWord> words)
    {
        SpeakerWordKey? last = null;
        foreach (var word in words)
        {
            if (last is { } previous && (previous.HebRefId != word.Key.HebRefId || previous.Position + 1 != word.Key.Position))
            {
                yield return (previous.HebRefId, previous.Position, false);
            }

            yield return (word.Key.HebRefId, word.Key.Position, true);
            last = word.Key;
        }
    }

    public async Task<ColorSpanResult> CreateAsync(ColorLayerViewer viewer, CreateColorSpanRequest request, CancellationToken token = default)
    {
        if (await RefusalAsync(viewer, request.Id, token) is { } refused)
        {
            return refused;
        }

        var (values, error) = await EncodeAsync(request.StyleId, request.BibleBookId, request.Chapter, request.Level, request.Verses, token);
        if (values is null)
        {
            return new ColorSpanResult(ColorWriteStatus.Ok, Error: error);
        }

        var result = await _spans.CreateAsync(viewer.UserId!.Value, request.Id, values, token);
        return await AnswerAsync(result, viewer, request.Id, values.BibleBookId, values.Chapter, request.Level, token);
    }

    public async Task<ColorSpanResult> UpdateAsync(ColorLayerViewer viewer, UpdateColorSpanRequest request, CancellationToken token = default)
    {
        if (await RefusalAsync(viewer, request.Id, token) is { } refused)
        {
            return refused;
        }

        if (await _spans.FindAsync(request.Id, request.SpanId, token) is not { } span)
        {
            return new ColorSpanResult(ColorWriteStatus.NotFound);
        }

        ColorSpanValues? content = null;
        if (request.Verses is not null)
        {
            var (values, error) = await EncodeAsync(request.StyleId, span.BibleBookId, span.Chapter, request.Level, request.Verses, token);
            if (values is null)
            {
                return new ColorSpanResult(ColorWriteStatus.Ok, Error: error);
            }

            content = values;
        }

        var result = await _spans.UpdateAsync(viewer.UserId!.Value, request.Id, request.SpanId, request.StyleId, content, token);
        return await AnswerAsync(result, viewer, request.Id, span.BibleBookId, span.Chapter, request.Level, token);
    }

    public async Task<ColorSpanResult> DeleteAsync(ColorLayerViewer viewer, DeleteColorSpanRequest request, CancellationToken token = default)
    {
        if (await RefusalAsync(viewer, request.Id, token) is { } refused)
        {
            return refused;
        }

        if (await _spans.FindAsync(request.Id, request.SpanId, token) is not { } span)
        {
            return new ColorSpanResult(ColorWriteStatus.NotFound);
        }

        var result = await _spans.DeleteAsync(viewer.UserId!.Value, request.Id, request.SpanId, token);
        return await AnswerAsync(result, viewer, request.Id, span.BibleBookId, span.Chapter, request.Level, token);
    }

    /// <summary>
    /// Refuses before anything about the text is answered. The repository checks the creator again on the locked layer row, which decides.
    /// </summary>
    private async Task<ColorSpanResult?> RefusalAsync(ColorLayerViewer viewer, int layerId, CancellationToken token)
    {
        if ((await _layers.ListAsync(viewer, layerId, token)).SingleOrDefault() is not { } layer)
        {
            return new ColorSpanResult(ColorWriteStatus.NotFound);
        }

        return viewer.UserId is { } userId && ColorLayerRules.MayWrite(layer.CreatorUserId, userId) ? null : new ColorSpanResult(ColorWriteStatus.Forbidden);
    }

    private async Task<ColorSpanResult> AnswerAsync(ColorWriteResult result, ColorLayerViewer viewer, int layerId, int bibleBookId, int chapter, int level,
        CancellationToken token) =>
        result.Status == ColorWriteStatus.Ok
            ? new ColorSpanResult(ColorWriteStatus.Ok, await GetAsync(viewer, layerId, bibleBookId, chapter, level, token))
            : new ColorSpanResult(result.Status);

    private async Task<(ColorSpanValues? Values, string? Error)> EncodeAsync(int styleId, int bibleBookId, int chapter, int level,
        IReadOnlyList<ColorSpanVerse> verses, CancellationToken token)
    {
        var text = await LoadAsync(bibleBookId, chapter, level, token);
        var baseRows = level == RevisionSql.BaseOnlyLevel ? text.ShownRows : await RowsAsync(bibleBookId, chapter, RevisionSql.BaseOnlyLevel, token);
        var baseWords = level == RevisionSql.BaseOnlyLevel ? text.Shown : GermanWords(baseRows, text.Originals).Words;

        var selected = verses
            .SelectMany(v => v.Positions.Select(p => new SpeakerWordKey(RevisionSql.HebRefId(bibleBookId, chapter, v.Verse), p)))
            .ToHashSet();
        if (selected.Count == 0 || !selected.IsSubsetOf(text.Shown.Select(w => w.Key)))
        {
            return (null, UnknownWord);
        }

        var sources = text.Originals.ToDictionary(o => o.Id);
        if (ColorTagResolver.Encode(baseWords, text.Shown, selected, sources.Keys.ToHashSet()) is not { } encoding)
        {
            return (null, NoCounterpart);
        }

        var words = text.Originals.Where(o => encoding.Source.Contains(o.Id)).Select(o => o.Key).ToList();
        var texts = baseRows.DistinctBy(r => (r.HebRefId, r.Position)).ToDictionary(r => new SpeakerWordKey(r.HebRefId, r.Position), r => r.Text);
        var german = encoding.Corrections
            .OrderBy(c => c.Key.HebRefId).ThenBy(c => c.Key.Position)
            .Select(c => new ColorSpanGermanRow
            {
                HebRefId = c.Key.HebRefId, PositionInVerse = c.Key.Position, Added = c.Value, WordHash = SourceKey.Hash(texts[c.Key]),
            })
            .ToList();

        return (new ColorSpanValues(styleId, bibleBookId, chapter, words, german), null);
    }

    private async Task<IReadOnlyList<SpeakerGermanRow>> RowsAsync(int bibleBookId, int chapter, int level, CancellationToken token)
    {
        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);
        var rows = await _words.GetGermanRowsAsync(bibleBookId, chapter, level, token);

        // the query also brings the neighbour verses; a tag stays within its chapter
        return rows.Where(r => r.HebRefId >= from && r.HebRefId <= to).ToList();
    }

    private async Task<Chapter> LoadAsync(int bibleBookId, int chapter, int level, CancellationToken token)
    {
        var hebrew = RevisionSql.IsHebrew(bibleBookId);
        // the same query as chapterOriginals, so verses and positions are those of the original panel
        var words = (await _originals.GetChapterOriginalWordsAsync(hebrew, bibleBookId, chapter, token)).DistinctBy(o => o.Id).ToList();
        var steps = (await _words.GetStepValuesAsync(hebrew, words.Select(w => w.Id).ToList(), token)).ToDictionary(r => r.StepWordId);
        var originals = words.Where(w => steps.ContainsKey(w.Id))
            .Select(w => new Source(w.Id, w.HebRefId, w.Position, new ColorSpanWordRow
            {
                LxxRefId = steps[w.Id].LxxRefId, Position = steps[w.Id].Position, Occurrence = steps[w.Id].Occurrence,
                WordHash = SourceKey.Hash(steps[w.Id].Text),
            }))
            .ToList();

        var rows = await RowsAsync(bibleBookId, chapter, level, token);
        var (german, linked) = GermanWords(rows, originals);

        return new Chapter(german, linked, originals, rows);
    }

    private static (IReadOnlyList<ColorGermanWord> Words, IReadOnlySet<int> Linked) GermanWords(IReadOnlyList<SpeakerGermanRow> rows,
        IReadOnlyList<Source> originals)
    {
        var verseOf = originals.ToDictionary(o => o.Id, o => o.HebRefId);
        var shown = rows.Select(r => new SpeakerWordKey(r.HebRefId, r.Position)).ToHashSet();
        var words = rows.GroupBy(r => (r.HebRefId, r.Position))
            .OrderBy(g => g.Key.HebRefId).ThenBy(g => g.Key.Position)
            .Select(g =>
            {
                var key = new SpeakerWordKey(g.Key.HebRefId, g.Key.Position);
                // a link to a word outside the chapter is still a link: such a word is not filled
                var (linking, parent) = GermanWordLinks.Of(key, g.ToList(), shown, id => verseOf.GetValueOrDefault(id) == key.HebRefId, _ => true);
                var added = g.Any(e => e.IsAddedWord) && !g.Any(e => !e.IsAddedWord && e.StepWordId is not null);
                return new ColorGermanWord(key, g.First().BasePosition, linking.Select(e => e.StepWordId!.Value).Distinct().ToList(), parent, added);
            })
            .ToList();

        return (words, rows.Where(r => r.StepWordId is not null).Select(r => r.StepWordId!.Value).ToHashSet());
    }

    /// <summary>Joins coloured words that follow each other in a verse.</summary>
    private static List<ColorRangeResponse> Ranges(IEnumerable<(int HebRefId, int Position, bool Coloured)> words)
    {
        var ranges = new List<ColorRangeResponse>();
        ColorRangeResponse? open = null;
        var openRefId = 0;
        foreach (var (hebRefId, position, coloured) in words)
        {
            if (!coloured)
            {
                open = null;
                continue;
            }

            if (open is not null && openRefId == hebRefId)
            {
                open.To = position;
                continue;
            }

            open = new ColorRangeResponse { Verse = hebRefId % 1000, From = position, To = position };
            openRefId = hebRefId;
            ranges.Add(open);
        }

        return ranges;
    }

    /// <summary>
    /// Ranges by verse and position, the address the client has. Where two words share a position and only one is coloured, it is listed by itself, as
    /// <c>originalShared</c> of the speakers does.
    /// </summary>
    private static (List<ColorRangeResponse>, List<ColorSharedWordResponse>) OriginalRanges(IReadOnlyList<Source> originals, IReadOnlySet<int> coloured)
    {
        var positions = originals.GroupBy(o => (o.HebRefId, o.Position))
            .OrderBy(g => g.Key.HebRefId).ThenBy(g => g.Key.Position)
            .Select(g => (g.Key, Words: g.OrderBy(o => o.Id).ToList()))
            .ToList();
        var ranges = Ranges(positions.Select(p => (p.Key.HebRefId, p.Key.Position, p.Words.All(o => coloured.Contains(o.Id)))));
        var shared = positions
            .Where(p => !p.Words.All(o => coloured.Contains(o.Id)))
            .SelectMany(p => p.Words.Select((word, occurrence) => (word, occurrence)))
            .Where(w => coloured.Contains(w.word.Id))
            .Select(w => new ColorSharedWordResponse { Verse = w.word.HebRefId % 1000, Position = w.word.Position, Occurrence = w.occurrence })
            .ToList();

        return (ranges, shared);
    }
}
