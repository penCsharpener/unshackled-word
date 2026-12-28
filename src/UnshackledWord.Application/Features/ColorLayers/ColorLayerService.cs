using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>Reads and writes colour layers and styles (roadmap 0044.3). The request validators check the shape, the repository checks the creator on the locked layer row.</summary>
public sealed class ColorLayerService
{
    private readonly IColorLayerRepository _repository;

    public ColorLayerService(IColorLayerRepository repository)
    {
        _repository = repository;
    }

    public async Task<ColorLayersResponse> ListAsync(ColorLayerViewer viewer, CancellationToken token = default) =>
        new() { Layers = await ReadAsync(viewer, null, token) };

    /// <summary>Null when there is no such layer or the viewer may not see it.</summary>
    public async Task<ColorLayerResponse?> GetAsync(ColorLayerViewer viewer, int layerId, CancellationToken token = default) =>
        (await ReadAsync(viewer, layerId, token)).SingleOrDefault();

    public Task<ColorWriteResult> CreateLayerAsync(int userId, CreateColorLayerRequest request, CancellationToken token = default) =>
        _repository.CreateLayerAsync(userId, request.Name.Trim(), TrimToNull(request.Description), token);

    public Task<ColorWriteResult> UpdateLayerAsync(int userId, UpdateColorLayerRequest request, CancellationToken token = default) =>
        _repository.UpdateLayerAsync(userId, request.Id, request.Name.Trim(), TrimToNull(request.Description), token);

    public Task<ColorWriteResult> DeleteLayerAsync(int userId, int layerId, CancellationToken token = default) =>
        _repository.DeleteLayerAsync(userId, layerId, token);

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
