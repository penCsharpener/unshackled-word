using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>What a write of a rule did; <see cref="Error"/> is set when the request does not fit the text.</summary>
public sealed record ColorBulkTagResult(ColorWriteResult Write, string? Error = null);

/// <summary>Writes rules (bulk tags) and tells what a rule hits (roadmap 0044.8).</summary>
public sealed class ColorBulkTagService
{
    public const string UnknownOccurrence = "An exception names no word of the original text.";
    public const string UnknownGroup = "No such word group.";
    public const int PageSize = 20;

    private readonly IColorLayerRepository _layers;
    private readonly IColorBulkTagRepository _rules;

    public ColorBulkTagService(IColorLayerRepository layers, IColorBulkTagRepository rules)
    {
        _layers = layers;
        _rules = rules;
    }

    public async Task<ColorBulkTagResult> CreateAsync(int userId, CreateColorBulkTagRequest request, CancellationToken token = default)
    {
        if (!await GroupsExistAsync(request, token))
        {
            return new ColorBulkTagResult(new ColorWriteResult(ColorWriteStatus.Ok), UnknownGroup);
        }

        if (await ExceptionRowsAsync(request.Exceptions, token) is not { } exceptions)
        {
            return new ColorBulkTagResult(new ColorWriteResult(ColorWriteStatus.Ok), UnknownOccurrence);
        }

        return new ColorBulkTagResult(await _rules.CreateAsync(userId, request.Id, ToValues(request), exceptions, token));
    }

    public async Task<ColorBulkTagResult> UpdateAsync(int userId, UpdateColorBulkTagRequest request, CancellationToken token = default)
    {
        if (!await GroupsExistAsync(request, token))
        {
            return new ColorBulkTagResult(new ColorWriteResult(ColorWriteStatus.Ok), UnknownGroup);
        }

        return new ColorBulkTagResult(await _rules.UpdateAsync(userId, request.Id, request.TagId, ToValues(request), token));
    }

    public Task<ColorWriteResult> DeleteAsync(int userId, DeleteColorBulkTagRequest request, CancellationToken token = default) =>
        _rules.DeleteAsync(userId, request.Id, request.TagId, token);

    public async Task<ColorBulkTagResult> AddExceptionAsync(int userId, ColorBulkTagExceptionRequest request, CancellationToken token = default)
    {
        var occurrence = new ColorOccurrenceDto { LxxRefId = request.LxxRefId, Position = request.Position, Occurrence = request.Occurrence };
        if (await ExceptionRowsAsync([occurrence], token) is not [var row])
        {
            return new ColorBulkTagResult(new ColorWriteResult(ColorWriteStatus.Ok), UnknownOccurrence);
        }

        return new ColorBulkTagResult(await _rules.AddExceptionAsync(userId, request.Id, request.TagId, row, token));
    }

    public Task<ColorWriteResult> RemoveExceptionAsync(int userId, ColorBulkTagExceptionRequest request, CancellationToken token = default) =>
        _rules.RemoveExceptionAsync(userId, request.Id, request.TagId, request.LxxRefId, request.Position, request.Occurrence, token);

    /// <summary>Null when <c>layerId</c> and <c>bulkTagId</c> name no rule the viewer may see.</summary>
    public async Task<ColorBulkTagPreviewResponse?> PreviewAsync(ColorLayerViewer viewer, PreviewColorBulkTagRequest request,
        CancellationToken token = default)
    {
        // a group that is gone since the draft was opened counts nothing; saving refuses it
        var groups = await _rules.GetGroupKeysAsync(request.GroupIds, token);
        var rule = new ColorRuleDefinition(Normalize(request.Keys).Union(groups.Values.SelectMany(k => k)).ToList(),
            Normalize(request.ExcludedKeys), request.WordClasses);
        var exceptions = await ExceptionRowsAsync(request.Exceptions, token) ?? [];
        if (request.BulkTagId is { } tagId)
        {
            if (request.LayerId is not { } layerId || (await _layers.ListAsync(viewer, layerId, token)).Count == 0
                || (await _rules.ListAsync(layerId, token)).SingleOrDefault(t => t.Id == tagId) is not { } stored)
            {
                return null;
            }

            exceptions = stored.Exceptions.Concat(exceptions).DistinctBy(e => (e.LxxRefId, e.Position, e.Occurrence)).ToList();
        }

        var response = new ColorBulkTagPreviewResponse { Page = request.Page, PageSize = PageSize };
        var listed = new List<(bool Hebrew, ColorRuleOccurrence Hit)>();
        var german = new Dictionary<bool, ILookup<int, (int HebRefId, int Position)>>();
        var keys = new List<ColorKeyCountDto>();
        foreach (var hebrew in new[] { true, false })
        {
            if (ColorRuleEvaluator.Filter(hebrew, [rule]) is not { } filter)
            {
                continue;
            }

            var words = await _rules.FindSourceWordsAsync(hebrew, filter, token);
            var all = ColorRuleEvaluator.Occurrences(hebrew, rule, exceptions, words).ToList();
            var links = await _rules.GetGermanLinksAsync(hebrew, all.Select(o => o.Word.StepWordId).ToList(), token);
            var coloured = ColorRuleEvaluator.German(links);
            german[hebrew] = coloured;

            var hits = all.Where(o => !o.Excluded).ToList();
            var count = hebrew ? response.OldTestament : response.NewTestament;
            count.SourceWords = hits.Count;
            count.GermanWords = hits.SelectMany(o => coloured[o.Word.StepWordId]).Distinct().Count();
            keys.AddRange(hits.GroupBy(o => o.Strongs).Select(g => new ColorKeyCountDto
            {
                Strongs = g.Key,
                SourceWords = g.Count(),
                GermanWords = g.SelectMany(o => coloured[o.Word.StepWordId]).Distinct().Count(),
            }));

            listed.AddRange(all.Where(o => (request.Book is null || o.Word.HebRefId / 1_000_000 == request.Book) && (!request.OnlyExceptions || o.Excluded))
                .Select(o => (hebrew, o)));
        }

        response.Keys = keys.OrderByDescending(k => k.SourceWords).ThenBy(k => k.Strongs, StringComparer.Ordinal).ToList();
        response.Total = listed.Count;

        var page = listed.Skip((request.Page - 1) * PageSize).Take(PageSize).ToList();
        var verses = page.SelectMany(p => german[p.Hebrew][p.Hit.Word.StepWordId].Select(w => w.HebRefId).Append(p.Hit.Word.HebRefId)).Distinct().ToList();
        var texts = page.Count == 0 ? [] : (await _rules.GetGermanWordsAsync(verses, token)).ToLookup(w => w.HebRefId).ToDictionary(g => g.Key, g => g.ToList());

        response.Occurrences = page.Select(p => ToHit(p.Hit, german[p.Hebrew][p.Hit.Word.StepWordId].ToList(),
            texts.TryGetValue(p.Hit.Word.HebRefId, out var verse) ? verse : [])).ToList();

        return response;
    }

    private static ColorHitDto ToHit(ColorRuleOccurrence hit, IReadOnlyList<(int HebRefId, int Position)> german, IReadOnlyList<ColorGermanTextRow> verse) =>
        new()
        {
            BibleBookId = hit.Word.HebRefId / 1_000_000,
            Chapter = hit.Word.HebRefId / 1_000 % 1_000,
            Verse = hit.Word.HebRefId % 1_000,
            LxxRefId = hit.Word.LxxRefId,
            Position = hit.Word.Position,
            Occurrence = hit.Word.Occurrence,
            Strongs = hit.Strongs,
            Original = hit.Word.Text,
            Excluded = hit.Excluded,
            Words = verse.Select(w => new ColorVerseWordDto { Position = w.Position, Text = w.Text }).ToList(),
            Hits = german.Where(w => w.HebRefId == hit.Word.HebRefId).Select(w => w.Position).Order().ToList(),
        };

    /// <summary>The exceptions with the hash of their word; null when one names no word.</summary>
    private async Task<IReadOnlyList<ColorExceptionRow>?> ExceptionRowsAsync(IReadOnlyList<ColorOccurrenceDto> occurrences, CancellationToken token)
    {
        if (occurrences.Count == 0)
        {
            return [];
        }

        var words = new Dictionary<(int, int, int), ColorSourceWordRow>();
        foreach (var testament in occurrences.GroupBy(o => o.LxxRefId / 1_000_000 <= 39))
        {
            var rows = await _rules.GetSourceWordsOfVersesAsync(testament.Key, testament.Select(o => o.LxxRefId).Distinct().ToList(), token);
            foreach (var row in rows)
            {
                words[(row.LxxRefId, row.Position, row.Occurrence)] = row;
            }
        }

        var result = new List<ColorExceptionRow>();
        foreach (var occurrence in occurrences.DistinctBy(o => (o.LxxRefId, o.Position, o.Occurrence)))
        {
            if (!words.TryGetValue((occurrence.LxxRefId, occurrence.Position, occurrence.Occurrence), out var word))
            {
                return null;
            }

            result.Add(new ColorExceptionRow
            {
                LxxRefId = word.LxxRefId, Position = word.Position, Occurrence = word.Occurrence, WordHash = SourceKey.Hash(word.Text),
            });
        }

        return result;
    }

    private async Task<bool> GroupsExistAsync(ColorRuleTargets request, CancellationToken token) =>
        (await _rules.GetGroupKeysAsync(request.GroupIds, token)).Count == request.GroupIds.Distinct().Count();

    private static ColorBulkTagValues ToValues(SaveColorBulkTagRequest request) =>
        new(request.StyleId, request.SortOrder, request.WordClasses.Distinct().ToList(), Normalize(request.Keys), Normalize(request.ExcludedKeys),
            request.GroupIds.Distinct().ToList());

    private static List<string> Normalize(IEnumerable<string> keys) =>
        keys.Select(ColorRuleMatcher.NormalizeKey).OfType<string>().Distinct().ToList();
}
