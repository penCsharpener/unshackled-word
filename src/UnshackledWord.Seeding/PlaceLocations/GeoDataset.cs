namespace UnshackledWord.Seeding.PlaceLocations;

/// <summary>A location of the present; <see cref="Source"/> is the origin of its coordinates, null when the dataset names none.</summary>
public sealed record GeoModernLocation(string Id, string Name, string? Source, bool HasOpenStreetMapShape);

/// <summary>A coordinate of an identification; <see cref="Kind"/> is a <see cref="UnshackledWord.Application.Features.PlaceLocations.GeoPointKinds"/> value.</summary>
public sealed record GeoPoint(double Longitude, double Latitude, string Kind, int? RadiusMeters, bool IsOpenStreetMap);

/// <summary>
/// One proposal where a place lies; without name and point for "unknown" or "not a place". <see cref="OnlyReference"/>: the modern location is not the place
/// itself but lies in it or beside it, such as Jerusalem for Judea or a wadi the place lies along.
/// </summary>
public sealed record GeoIdentification(int Score, string? ModernName, GeoPoint? Point, bool OnlyReference = false);

/// <summary>A place of the Bible; <see cref="StepNames"/> are STEP's keys without range, <see cref="Verses"/> reference ids in English counting.</summary>
public sealed record GeoAncientPlace(string Id, string Name, string UrlSlug, string? Type, IReadOnlyList<string> StepNames, IReadOnlySet<int> Verses,
    IReadOnlyList<GeoIdentification> Identifications);
