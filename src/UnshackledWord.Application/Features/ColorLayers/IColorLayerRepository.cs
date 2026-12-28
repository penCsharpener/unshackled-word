namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>
/// Colour layers and their styles (roadmap 0044.3). Every write below a layer locks the layer row, checks the creator on it and sets <c>UpdatedAt</c>, all in one
/// transaction.
/// </summary>
public interface IColorLayerRepository
{
    /// <summary>The layers the viewer may see, by name. With <paramref name="layerId"/> only this one.</summary>
    Task<IReadOnlyList<ColorLayerRecord>> ListAsync(ColorLayerViewer viewer, int? layerId = null, CancellationToken token = default);

    /// <summary>The styles of the layers in legend order.</summary>
    Task<IReadOnlyList<ColorStyleRecord>> ListStylesAsync(IReadOnlyCollection<int> layerIds, CancellationToken token = default);

    Task<ColorWriteResult> CreateLayerAsync(int userId, string name, string? description, CancellationToken token = default);

    Task<ColorWriteResult> UpdateLayerAsync(int userId, int layerId, string name, string? description, CancellationToken token = default);

    Task<ColorWriteResult> DeleteLayerAsync(int userId, int layerId, CancellationToken token = default);

    /// <summary>Sets <c>InSeed</c>, for maintainers; the creator is not asked and <c>UpdatedAt</c> stays, because the layer itself does not change.</summary>
    Task<ColorWriteResult> SetInSeedAsync(int layerId, bool inSeed, CancellationToken token = default);

    /// <summary>
    /// Hides or shows a layer, for maintainers, and writes it to the admin log in the same transaction. Showing a layer that is not hidden, or hiding it
    /// again with the same reason, changes and logs nothing.
    /// </summary>
    Task<ColorWriteResult> SetHiddenAsync(int maintainerId, int layerId, bool hidden, string? reason, CancellationToken token = default);

    Task<ColorWriteResult> CreateStyleAsync(int userId, int layerId, ColorStyleValues style, CancellationToken token = default);

    Task<ColorWriteResult> UpdateStyleAsync(int userId, int layerId, int styleId, ColorStyleValues style, CancellationToken token = default);

    /// <summary>Tags and rules of the style move to <paramref name="moveTo"/> or go with it; see <see cref="ColorLayerRules.CheckStyleDelete"/>.</summary>
    Task<ColorWriteResult> DeleteStyleAsync(int userId, int layerId, int styleId, int? moveTo, bool withTags, CancellationToken token = default);
}
