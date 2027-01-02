using UnshackledWord.Application.Features.PlaceLocations;

namespace UnshackledWord.Seeding.PlaceLocations;

/// <summary>The location of a place as it is stored; <see cref="PointDropped"/> tells that a secure point was left out for its origin.</summary>
public sealed record GeoLocation(string Certainty, string? ModernName, GeoPoint? Point, bool PointDropped = false);

/// <summary>How sure the dataset is about the location of a place (roadmap 0048, 04-matching.md).</summary>
public static class LocationCertainty
{
    /// <summary>The dataset reads 500 as 50 % confidence.</summary>
    public const int SecureScore = 500;

    /// <summary>How far the best identification has to lead the next one; our own choice.</summary>
    public const int SecureLead = 300;

    public static GeoLocation Classify(IReadOnlyList<GeoIdentification> identifications)
    {
        var ranked = identifications.OrderByDescending(i => i.Score).ToList();
        if (ranked is not [{ Point: { } point } best, ..])
        {
            return new GeoLocation(GeoCertainties.Unknown, null, null);
        }

        if (best.Score < SecureScore || (ranked.Count > 1 && best.Score - ranked[1].Score < SecureLead))
        {
            return new GeoLocation(GeoCertainties.Disputed, null, null);
        }

        return point.IsOpenStreetMap
            ? new GeoLocation(GeoCertainties.Unknown, best.ModernName, null, PointDropped: true)
            : new GeoLocation(GeoCertainties.Secure, best.ModernName, point);
    }

    /// <summary>The proposed locations by name, best first; one the votes speak against (score 0 or less) is left out.</summary>
    public static IEnumerable<(string ModernName, int Score)> Candidates(IReadOnlyList<GeoIdentification> identifications) =>
        identifications.Where(i => i.ModernName is not null && i.Score > 0)
            .OrderByDescending(i => i.Score)
            .Select(i => (i.ModernName!, i.Score))
            .DistinctBy(c => c.Item1);
}
