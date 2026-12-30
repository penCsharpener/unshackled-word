namespace UnshackledWord.Domain.WebApi.ColorLayers;

public static class ColorGroupLimits
{
    public const int Name = 60;
    public const int Description = 500;
    public const int Keys = 1000;
    public const int PerBulkTag = 20;
}

public class SaveColorGroupRequest
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>The Strong's numbers of the group, all of them: a write replaces the ones before.</summary>
    public List<string> Keys { get; set; } = [];
}

public sealed class UpdateColorGroupRequest : SaveColorGroupRequest
{
    public int Id { get; set; }
}

public sealed class ColorGroupIdRequest
{
    public int Id { get; set; }
}

public sealed class ColorGroupResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int KeyCount { get; set; }

    /// <summary>Rules of all colour layers that use the group; it cannot be deleted while there are any.</summary>
    public int RuleCount { get; set; }

    /// <summary>Only in the answer about one group.</summary>
    public List<string>? Keys { get; set; }

    /// <summary>The colour layers whose rules use the group, without hidden ones. Only in the answer about one group.</summary>
    public List<ColorGroupLayerResponse>? Layers { get; set; }
}

public sealed class ColorGroupLayerResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int RuleCount { get; set; }
}

public sealed class ColorGroupsResponse
{
    public List<ColorGroupResponse> Groups { get; set; } = [];
}
