using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.PlaceLocations;

namespace UnshackledWord.Seeding.PlaceLocations;

/// <summary>
/// Reads <c>modern.jsonl</c> and <c>ancient.jsonl</c> of OpenBible.info (roadmap 0048.1). The files are untrusted: a broken line, an unknown value or a
/// coordinate out of range is reported in <c>errors</c> and left out. The description fields hold markup and are not read.
/// </summary>
public static partial class GeoDatasetReader
{
    private const string StepSource = "s3b25cf";
    private const string OpenStreetMap = "osm";
    private const int MaxNameLength = 100;
    private const int MaxTypeLength = 50;

    public static Dictionary<string, GeoModernLocation> ReadModern(IEnumerable<string> lines, ICollection<string> errors)
    {
        var locations = new Dictionary<string, GeoModernLocation>(StringComparer.Ordinal);
        foreach (var location in ReadLines(lines, "modern", ParseModern, errors))
        {
            locations[location.Id] = location;
        }

        return locations;
    }

    public static List<GeoAncientPlace> ReadAncient(IEnumerable<string> lines, IReadOnlyDictionary<string, GeoModernLocation> modern,
        ICollection<string> errors) =>
        ReadLines(lines, "ancient", root => ParseAncient(root, modern, errors), errors).DistinctBy(p => p.Id).ToList();

    private static IEnumerable<T> ReadLines<T>(IEnumerable<string> lines, string file, Func<JsonElement, T> parse, ICollection<string> errors)
        where T : class
    {
        var number = 0;
        foreach (var line in lines)
        {
            number++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            T? item = null;
            try
            {
                using var document = JsonDocument.Parse(line);
                item = parse(document.RootElement);
            }
            catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
            {
                errors.Add($"{file} line {number}: {exception.Message}");
            }

            if (item is not null)
            {
                yield return item;
            }
        }
    }

    private static GeoModernLocation ParseModern(JsonElement root) => new(
        Checked(root, "id", ModernId()),
        Name(root),
        root.TryGetProperty("coordinates_source", out var source) ? Text(source, "type") : null,
        Text(root, "geometry_credit") == OpenStreetMap);

    private static GeoAncientPlace ParseAncient(JsonElement root, IReadOnlyDictionary<string, GeoModernLocation> modern, ICollection<string> errors)
    {
        var id = Checked(root, "id", AncientId());
        var verses = Items(root, "verses").Select(v => int.Parse(Text(v, "sort") ?? "", NumberStyles.None, CultureInfo.InvariantCulture)).ToHashSet();
        var identifications = Items(root, "identifications").Select(i => ParseIdentification(id, i, modern, errors)).ToList();

        return new GeoAncientPlace(id, Name(root), Checked(root, "url_slug", UrlSlug()), Items(root, "types").Select(t => t.GetString()).FirstOrDefault(t => t?.Length <= MaxTypeLength),
            StepNames(root), verses, identifications);
    }

    private static GeoIdentification ParseIdentification(string placeId, JsonElement identification, IReadOnlyDictionary<string, GeoModernLocation> modern,
        ICollection<string> errors)
    {
        var score = identification.GetProperty("score").GetProperty("time_total").GetInt32();
        // the resolutions are ordered, best first; those without a coordinate say "unknown" or "not a place"
        var resolution = Items(identification, "resolutions").FirstOrDefault(r => r.TryGetProperty("lonlat", out _));
        if (resolution.ValueKind is JsonValueKind.Undefined)
        {
            return new GeoIdentification(score, null, null);
        }

        // without its location nothing tells the origin of the coordinate, so it is not used
        if (Text(resolution, "modern_basis_id") is not { } modernId || !modern.TryGetValue(modernId, out var location))
        {
            errors.Add($"{placeId}: an identification names no known location");
            return new GeoIdentification(score, null, null);
        }

        // "<" in, ">" around, "along", "on", "near"; absent when the place is the location itself
        return new GeoIdentification(score, location.Name, ParsePoint(placeId, resolution, location, errors), Text(resolution, "modifier") is not null);
    }

    private static GeoPoint? ParsePoint(string placeId, JsonElement resolution, GeoModernLocation location, ICollection<string> errors)
    {
        var type = Text(resolution, "lonlat_type");
        var kind = type switch
        {
            "point" => GeoPointKinds.Point,
            "settlement" => GeoPointKinds.Settlement,
            "center" => GeoPointKinds.Center,
            "representative point" => GeoPointKinds.Region,
            _ => null,
        };
        if (kind is null)
        {
            errors.Add($"{placeId}: unknown kind of point '{type}'");
            return null;
        }

        var parts = (Text(resolution, "lonlat") ?? "").Split(',');
        if (parts.Length != 2 || !TryDegrees(parts[0], 180, out var longitude) || !TryDegrees(parts[1], 90, out var latitude))
        {
            errors.Add($"{placeId}: bad coordinate");
            return null;
        }

        int? radius = resolution.TryGetProperty("geometry_radius_meters", out var meters) && meters.TryGetInt32(out var value) && value > 0 ? value : null;
        return new GeoPoint(longitude, latitude, kind, kind == GeoPointKinds.Center ? radius : null, IsOpenStreetMap(resolution, location));
    }

    /// <summary>
    /// True when the coordinate comes from OpenStreetMap (ODbL): by its named origin, or computed from a shape of OpenStreetMap. Needed for the licence, do
    /// not remove. A coordinate without a named origin counts as computed.
    /// </summary>
    private static bool IsOpenStreetMap(JsonElement resolution, GeoModernLocation location)
    {
        if (location.Source == OpenStreetMap)
        {
            return true;
        }

        var computed = location.Source is null || location.Source.StartsWith("representative_point", StringComparison.Ordinal);
        return computed && (location.HasOpenStreetMapShape || HasOpenStreetMapRole(resolution));
    }

    private static bool HasOpenStreetMapRole(JsonElement resolution) =>
        resolution.TryGetProperty("geojson_roles", out var roles)
        && roles.ValueKind is JsonValueKind.Object
        && roles.EnumerateObject().Any(r => Text(r.Value, "geometry_credit") == OpenStreetMap);

    private static List<string> StepNames(JsonElement root)
    {
        if (!root.TryGetProperty("linked_data", out var linked) || !linked.TryGetProperty(StepSource, out var step))
        {
            return [];
        }

        var names = Items(step, "ids").Select(i => i.GetString()).Append(Text(step, "id"));
        return names.OfType<string>().Distinct(StringComparer.Ordinal).ToList();
    }

    private static bool TryDegrees(string text, double limit, out double degrees) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out degrees)
        && Math.Abs(degrees) <= limit;

    private static IEnumerable<JsonElement> Items(JsonElement element, string property) =>
        element.TryGetProperty(property, out var items) && items.ValueKind is JsonValueKind.Array ? items.EnumerateArray() : [];

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind is JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind is JsonValueKind.String
            ? value.GetString()
            : null;

    private static string Name(JsonElement root) => Text(root, "friendly_id") is { Length: > 0 and <= MaxNameLength } name && !name.Contains('<')
        ? name
        : throw new FormatException("bad friendly_id");

    private static string Checked(JsonElement root, string property, Regex pattern) => Text(root, property) is { } value && pattern.IsMatch(value)
        ? value
        : throw new FormatException($"bad {property}");

    [GeneratedRegex(@"\Aa[0-9a-f]{6}\z")]
    private static partial Regex AncientId();

    [GeneratedRegex(@"\Am[0-9a-f]{6}\z")]
    private static partial Regex ModernId();

    [GeneratedRegex(@"\A[a-z0-9-]{1,100}\z")]
    private static partial Regex UrlSlug();
}
