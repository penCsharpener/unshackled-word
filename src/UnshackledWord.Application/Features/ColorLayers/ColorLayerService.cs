using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>Reads and writes colour layers and styles (roadmap 0044.3). The request validators check the shape, the repository checks the creator on the locked layer row.</summary>
public sealed class ColorLayerService
{
    private readonly IColorLayerRepository _repository;

    private readonly IColorBulkTagRepository _rules;

    public ColorLayerService(IColorLayerRepository repository, IColorBulkTagRepository rules)
    {
        _repository = repository;
        _rules = rules;
    }

    public async Task<ColorLayersResponse> ListAsync(ColorLayerViewer viewer, CancellationToken token = default) =>
        new() { Layers = await ReadAsync(viewer, null, token) };

    /// <summary>Null when there is no such layer or the viewer may not see it.</summary>
    public async Task<ColorLayerResponse?> GetAsync(ColorLayerViewer viewer, int layerId, CancellationToken token = default)
    {
        if ((await ReadAsync(viewer, layerId, token)).SingleOrDefault() is not { } layer)
        {
            return null;
        }

        layer.BulkTags = await BulkTagsAsync(layerId, token);

        return layer;
    }

    /// <summary>The rules of a layer with the number of source words each hits in the whole Bible.</summary>
    private async Task<List<ColorBulkTagDto>> BulkTagsAsync(int layerId, CancellationToken token)
    {
        var tags = await _rules.ListAsync(layerId, token);
        if (tags.Count == 0)
        {
            return [];
        }

        // one read per testament for all rules together
        var counts = tags.ToDictionary(t => t.Id, _ => 0);
        var definitions = tags.Select(t => t.Definition).ToList();
        foreach (var hebrew in new[] { true, false })
        {
            if (ColorRuleEvaluator.Filter(hebrew, definitions) is not { } filter)
            {
                continue;
            }

            var words = await _rules.FindSourceWordsAsync(hebrew, filter, token);
            foreach (var tag in tags)
            {
                counts[tag.Id] += ColorRuleEvaluator.Occurrences(hebrew, tag.Definition, tag.Exceptions, words).Count(o => !o.Excluded);
            }
        }

        return tags.Select(tag => new ColorBulkTagDto
        {
            Id = tag.Id,
            StyleId = tag.StyleId,
            SortOrder = tag.SortOrder,
            WordClasses = tag.WordClasses.ToList(),
            Keys = tag.Keys,
            ExcludedKeys = tag.ExcludedKeys,
            GroupIds = tag.GroupIds,
            HitCount = counts[tag.Id],
            ExceptionCount = tag.Exceptions.Count,
        }).ToList();
    }

    public Task<ColorWriteResult> CreateLayerAsync(int userId, CreateColorLayerRequest request, CancellationToken token = default) =>
        _repository.CreateLayerAsync(userId, request.Name.Trim(), TrimToNull(request.Description), token);

    public Task<ColorWriteResult> UpdateLayerAsync(int userId, UpdateColorLayerRequest request, CancellationToken token = default) =>
        _repository.UpdateLayerAsync(userId, request.Id, request.Name.Trim(), TrimToNull(request.Description), token);

    public Task<ColorWriteResult> DeleteLayerAsync(int userId, int layerId, CancellationToken token = default) =>
        _repository.DeleteLayerAsync(userId, layerId, token);

    /// <summary>Maintainers only: marks the layer for the seed export or takes it out.</summary>
    public Task<ColorWriteResult> SetInSeedAsync(SetColorLayerSeedRequest request, CancellationToken token = default) =>
        _repository.SetInSeedAsync(request.Id, request.InSeed, token);

    /// <summary>Maintainers only: hides the layer from everybody but its creator and maintainers, or shows it again.</summary>
    public Task<ColorWriteResult> SetHiddenAsync(int maintainerId, SetColorLayerHiddenRequest request, CancellationToken token = default) =>
        _repository.SetHiddenAsync(maintainerId, request.Id, request.Hidden, TrimToNull(request.Reason), token);

    public Task<ColorWriteResult> CreateStyleAsync(int userId, CreateColorStyleRequest request, CancellationToken token = default) =>
        _repository.CreateStyleAsync(userId, request.Id, ToValues(request), token);

    public Task<ColorWriteResult> UpdateStyleAsync(int userId, UpdateColorStyleRequest request, CancellationToken token = default) =>
        _repository.UpdateStyleAsync(userId, request.Id, request.StyleId, ToValues(request), token);

    public Task<ColorWriteResult> DeleteStyleAsync(int userId, DeleteColorStyleRequest request, CancellationToken token = default) =>
        _repository.DeleteStyleAsync(userId, request.Id, request.StyleId, request.MoveTo, request.WithTags, token);

    private async Task<List<ColorLayerResponse>> ReadAsync(ColorLayerViewer viewer, int? layerId, CancellationToken token)
    {
        var layers = await _repository.ListAsync(viewer, layerId, token);
        if (layers.Count == 0)
        {
            return [];
        }

        var styles = (await _repository.ListStylesAsync(layers.Select(l => l.Id).ToList(), token)).ToLookup(s => s.LayerId);

        return layers.Select(layer => ToResponse(layer, styles[layer.Id], viewer)).ToList();
    }

    private static ColorLayerResponse ToResponse(ColorLayerRecord layer, IEnumerable<ColorStyleRecord> styles, ColorLayerViewer viewer) => new()
    {
        Id = layer.Id,
        Name = layer.Name,
        Description = layer.Description,
        Mine = viewer.UserId is { } userId && ColorLayerRules.MayWrite(layer.CreatorUserId, userId),
        Imported = layer.CreatorUserId is null,
        AuthorName = viewer.UserId is null ? null : layer.CreatorName,
        Hidden = layer.HiddenAt is not null,
        HiddenReason = layer.HiddenReason,
        InSeed = viewer.IsMaintainer ? layer.InSeed : null,
        SpanCount = layer.SpanCount,
        BulkTagCount = layer.BulkTagCount,
        UpdatedAt = layer.UpdatedAt,
        Styles = styles.Select(ToDto).ToList(),
    };

    private static ColorStyleDto ToDto(ColorStyleRecord style) => new()
    {
        Id = style.Id,
        Name = style.Name,
        SortOrder = style.SortOrder,
        Background = style.Background,
        Brackets = style.Brackets,
        Quotes = style.Quotes,
        QuotesDouble = style.QuotesDouble,
        Underline = style.Underline,
        DottedUnderline = style.DottedUnderline,
        Box = style.Box,
        Circle = style.Circle,
        MarginLine = style.MarginLine,
        Bold = style.Bold,
        Italic = style.Italic,
        SpanCount = style.SpanCount,
        BulkTagCount = style.BulkTagCount,
    };

    private static ColorStyleValues ToValues(SaveColorStyleRequest request) =>
        new(request.Name.Trim(), request.SortOrder, request.Background, request.Brackets, request.Quotes, request.QuotesDouble, request.Underline,
            request.DottedUnderline, request.Box, request.Circle, request.MarginLine, request.Bold, request.Italic);

    private static string? TrimToNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
