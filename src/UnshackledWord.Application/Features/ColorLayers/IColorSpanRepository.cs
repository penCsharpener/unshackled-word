namespace UnshackledWord.Application.Features.ColorLayers;

/// <summary>
/// Reader tags of colour layers (roadmap 0044.4). Writes lock the layer row, check the creator and the style on it and set <c>UpdatedAt</c>, all in one
/// transaction.
/// </summary>
public interface IColorSpanRepository
{
    /// <summary>The tags of one chapter in the order they were made, with their words and corrections.</summary>
    Task<IReadOnlyList<ColorSpanRecord>> ListAsync(int layerId, int bibleBookId, int chapter, CancellationToken token = default);

    /// <summary>Every tag of the layer with its words and corrections, for the list of the layer page.</summary>
    Task<IReadOnlyList<ColorSpanRecord>> ListLayerAsync(int layerId, CancellationToken token = default);

    /// <summary>One tag of the layer without its words, null when there is none.</summary>
    Task<ColorSpanRecord?> FindAsync(int layerId, int spanId, CancellationToken token = default);

    Task<ColorWriteResult> CreateAsync(int userId, int layerId, ColorSpanValues span, CancellationToken token = default);

    /// <summary>Changes the style and, with <paramref name="content"/>, replaces chapter, words and corrections.</summary>
    Task<ColorWriteResult> UpdateAsync(int userId, int layerId, int spanId, int styleId, ColorSpanValues? content, CancellationToken token = default);

    Task<ColorWriteResult> DeleteAsync(int userId, int layerId, int spanId, CancellationToken token = default);
}
