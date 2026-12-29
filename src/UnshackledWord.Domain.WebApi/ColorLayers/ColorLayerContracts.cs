namespace UnshackledWord.Domain.WebApi.ColorLayers;

/// <summary>
/// The colours of a mark (roadmap 0044): a name of a design token, or a user's own colour as <c>#rrggbb</c>. Same rule as
/// the check constraints of <c>ColorStyles</c>.
/// </summary>
public static partial class ColorNames
{
    public static readonly string[] All = ["yellow", "orange", "red", "pink", "purple", "blue", "teal", "green", "brown", "grey"];

    public static bool IsColor(string value) => All.Contains(value) || Custom().IsMatch(value);

    [System.Text.RegularExpressions.GeneratedRegex(@"^#[0-9a-f]{6}\z")]
    private static partial System.Text.RegularExpressions.Regex Custom();
}

/// <summary>The marks of a style: every kind at most once, in any combination. A colour is one <see cref="ColorNames.IsColor"/> accepts, null = no such mark.</summary>
public abstract class ColorMarks
{
    public string? Background { get; set; }
    public string? Brackets { get; set; }
    public string? Quotes { get; set; }

    /// <summary>Double instead of single quote marks; only together with <see cref="Quotes"/>.</summary>
    public bool QuotesDouble { get; set; }

    public string? Underline { get; set; }
    public string? DottedUnderline { get; set; }
    public string? Box { get; set; }
    public string? Circle { get; set; }
    public string? MarginLine { get; set; }
    public bool Bold { get; set; }
    public bool Italic { get; set; }
}

public sealed class ColorStyleDto : ColorMarks
{
    public int Id { get; set; }

    /// <summary>The meaning, shown in the legend.</summary>
    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    /// <summary>Reader tags with this style.</summary>
    public int SpanCount { get; set; }

    /// <summary>Rules (bulk tags) with this style.</summary>
    public int BulkTagCount { get; set; }
}

/// <summary>One colour layer with its styles in legend order.</summary>
public sealed class ColorLayerResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>True when the caller created the layer and may edit it.</summary>
    public bool Mine { get; set; }

    /// <summary>True for a layer without creator (from the seed): read-only for everybody.</summary>
    public bool Imported { get; set; }

    /// <summary>Only for signed-in callers.</summary>
    public string? AuthorName { get; set; }

    /// <summary>Hidden by a maintainer; only the creator and maintainers get such a layer at all.</summary>
    public bool Hidden { get; set; }

    public string? HiddenReason { get; set; }

    /// <summary>Picked for the seed export; only for maintainers, omitted for everybody else.</summary>
    public bool? InSeed { get; set; }

    /// <summary>Reader tags of the whole layer.</summary>
    public int SpanCount { get; set; }

    /// <summary>Rules (bulk tags) of the whole layer.</summary>
    public int BulkTagCount { get; set; }

    public DateTime UpdatedAt { get; set; }
    public List<ColorStyleDto> Styles { get; set; } = [];

    /// <summary>The rules in their order; only in the answer for one layer, omitted in the list.</summary>
    public List<ColorBulkTagDto>? BulkTags { get; set; }
}

/// <summary>Answer of <c>GET api/colorLayers</c>.</summary>
public sealed class ColorLayersResponse
{
    public List<ColorLayerResponse> Layers { get; set; } = [];
}

/// <summary><c>GET api/colorLayers/{id}</c>.</summary>
public sealed class GetColorLayerRequest
{
    public int Id { get; set; }
}

/// <summary>Body of <c>POST api/colorLayers</c>. The creator is the signed-in user, never a field of the body.</summary>
public sealed class CreateColorLayerRequest
{
    /// <summary>1..80 characters.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>At most 500 characters.</summary>
    public string? Description { get; set; }

    /// <summary>Must be true: the creator confirms that the layer is public and CC0.</summary>
    public bool Cc0 { get; set; }
}

/// <summary><c>PUT api/colorLayers/{id}</c>. Creator only.</summary>
public sealed class UpdateColorLayerRequest
{
    /// <summary>Route parameter.</summary>
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}

/// <summary><c>DELETE api/colorLayers/{id}</c>: the layer with all its styles, tags and rules. Creator only.</summary>
public sealed class DeleteColorLayerRequest
{
    public int Id { get; set; }
}

/// <summary><c>PUT api/maintainer/colorLayers/{id}/seed</c>. Admin and maintainer.</summary>
public sealed class SetColorLayerSeedRequest
{
    /// <summary>Route parameter.</summary>
    public int Id { get; set; }

    public bool InSeed { get; set; }
}

/// <summary><c>PUT api/maintainer/colorLayers/{id}/hidden</c>. Admin and maintainer.</summary>
public sealed class SetColorLayerHiddenRequest
{
    /// <summary>Route parameter.</summary>
    public int Id { get; set; }

    public bool Hidden { get; set; }

    /// <summary>Required for hiding, at most 300 characters; the creator sees it. For showing it only goes to the admin log.</summary>
    public string? Reason { get; set; }
}

/// <summary>What creating and updating a style have in common.</summary>
public abstract class SaveColorStyleRequest : ColorMarks
{
    /// <summary>Route parameter: the layer.</summary>
    public int Id { get; set; }

    /// <summary>1..60 characters.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Place in the legend. Omitted: at the end for a new style, unchanged for an existing one.</summary>
    public int? SortOrder { get; set; }
}

/// <summary><c>POST api/colorLayers/{id}/styles</c>. Creator only.</summary>
public sealed class CreateColorStyleRequest : SaveColorStyleRequest;

/// <summary><c>PUT api/colorLayers/{id}/styles/{styleId}</c>: replaces name and all marks. Creator only.</summary>
public sealed class UpdateColorStyleRequest : SaveColorStyleRequest
{
    /// <summary>Route parameter.</summary>
    public int StyleId { get; set; }
}

/// <summary><c>DELETE api/colorLayers/{id}/styles/{styleId}?moveTo=|withTags=true</c>. Creator only.</summary>
public sealed class DeleteColorStyleRequest
{
    public int Id { get; set; }
    public int StyleId { get; set; }

    /// <summary>Query: another style of the layer that takes over the tags and rules.</summary>
    public int? MoveTo { get; set; }

    /// <summary>Query: delete the tags and rules with the style.</summary>
    public bool WithTags { get; set; }
}

/// <summary>409 answer: the style is in use and the request did not say what happens to its tags.</summary>
public sealed class ColorStyleInUseResponse
{
    public int SpanCount { get; set; }
    public int BulkTagCount { get; set; }
}
