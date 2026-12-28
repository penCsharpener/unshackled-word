namespace UnshackledWord.Application.Features.ColorLayers;

public static class ColorLayerLimits
{
    public const int LayersPerUser = 20;
    public const int StylesPerLayer = 30;
    public const int LayerName = 80;
    public const int LayerDescription = 500;
    public const int HiddenReason = 300;
    public const int StyleName = 60;
    public const int SpansPerLayer = 5000;
    public const int BulkTagsPerLayer = 100;
    public const int KeysPerBulkTag = 200;
    public const int ExceptionsPerRequest = 5000;
}

/// <summary>Who asks: anonymous (null id), a user, or a maintainer, who also sees hidden layers of others.</summary>
public sealed record ColorLayerViewer(int? UserId, bool IsMaintainer);

/// <summary>One layer as stored, with the counts of its tags.</summary>
public sealed class ColorLayerRecord
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int? CreatorUserId { get; init; }
    public bool InSeed { get; init; }
    public string? CreatorName { get; init; }
    public DateTime? HiddenAt { get; init; }
    public string? HiddenReason { get; init; }
    public DateTime UpdatedAt { get; init; }
    public int SpanCount { get; init; }
    public int BulkTagCount { get; init; }
}

/// <summary>One style as stored, with the counts of its tags.</summary>
public sealed class ColorStyleRecord
{
    public int Id { get; init; }
    public int LayerId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int SortOrder { get; init; }
    public string? Background { get; init; }
    public string? Brackets { get; init; }
    public string? Quotes { get; init; }
    public bool QuotesDouble { get; init; }
    public string? Underline { get; init; }
    public string? DottedUnderline { get; init; }
    public string? Box { get; init; }
    public string? Circle { get; init; }
    public string? MarginLine { get; init; }
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public int SpanCount { get; init; }
    public int BulkTagCount { get; init; }
}

/// <summary>The columns a write sets; <see cref="SortOrder"/> null = at the end (new) or unchanged (existing).</summary>
public sealed record ColorStyleValues(string Name, int? SortOrder, string? Background, string? Brackets, string? Quotes, bool QuotesDouble, string? Underline,
    string? DottedUnderline, string? Box, string? Circle, string? MarginLine, bool Bold, bool Italic);

public sealed record ColorStyleUsage(int SpanCount, int BulkTagCount)
{
    public bool Any => SpanCount > 0 || BulkTagCount > 0;
}

public enum ColorWriteStatus
{
    Ok,

    /// <summary>No such layer or style.</summary>
    NotFound,

    /// <summary>The caller did not create the layer, or it has no creator.</summary>
    Forbidden,

    /// <summary>The user has all layers, or the layer all styles, reader tags or rules it may have.</summary>
    LimitReached,

    /// <summary><c>moveTo</c> is not another style of the same layer.</summary>
    BadMoveTarget,

    /// <summary>The style has tags and the request did not say what happens to them.</summary>
    InUse,
}

/// <summary>What a write did. <see cref="Id"/> is the written layer or style when <see cref="Status"/> is Ok; <see cref="Usage"/> comes with InUse.</summary>
public sealed record ColorWriteResult(ColorWriteStatus Status, int Id = 0, ColorStyleUsage? Usage = null)
{
    public static ColorWriteResult Ok(int id) => new(ColorWriteStatus.Ok, id);
}

/// <summary>A source word of a reader tag, addressed as in <c>SpeakerWordTags</c>.</summary>
public sealed class ColorSpanWordRow
{
    public int SpanId { get; set; }
    public int LxxRefId { get; set; }
    public int Position { get; set; }
    public short Occurrence { get; set; }
    public string WordHash { get; set; } = string.Empty;
}

/// <summary>A correction of a reader tag for a word of the unrevised Elb1871.</summary>
public sealed class ColorSpanGermanRow
{
    public int SpanId { get; set; }
    public int HebRefId { get; set; }
    public int PositionInVerse { get; set; }
    public bool Added { get; set; }
    public string WordHash { get; set; } = string.Empty;
}

/// <summary>One reader tag as stored.</summary>
public sealed class ColorSpanRecord
{
    public int Id { get; set; }
    public int StyleId { get; set; }
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public List<ColorSpanWordRow> Words { get; set; } = [];
    public List<ColorSpanGermanRow> German { get; set; } = [];
}

/// <summary>What a write of a reader tag sets; <c>SpanId</c> of the rows is not used.</summary>
public sealed record ColorSpanValues(int StyleId, int BibleBookId, int Chapter, IReadOnlyList<ColorSpanWordRow> Words,
    IReadOnlyList<ColorSpanGermanRow> German);

/// <summary>The write rules that need the locked rows, free of database code.</summary>
public static class ColorLayerRules
{
    /// <summary>Only the creator writes, no matter which role the caller has. A layer without creator (imported) refuses every write.</summary>
    public static bool MayWrite(int? creatorUserId, int userId) => creatorUserId == userId;

    /// <summary>What deleting a style does: Ok (go ahead), InUse or BadMoveTarget. <paramref name="moveTargetInLayer"/>: the target exists in the same layer.</summary>
    public static ColorWriteStatus CheckStyleDelete(ColorStyleUsage usage, int styleId, int? moveTo, bool moveTargetInLayer, bool withTags)
    {
        if (moveTo is { } target)
        {
            return target != styleId && moveTargetInLayer ? ColorWriteStatus.Ok : ColorWriteStatus.BadMoveTarget;
        }

        return usage.Any && !withTags ? ColorWriteStatus.InUse : ColorWriteStatus.Ok;
    }
}
