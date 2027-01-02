using UnshackledWord.Domain.WebApi.PlaceLocations;

namespace UnshackledWord.Application.Features.PlaceLocations;

/// <summary>Turns a stored place into what the reader is shown (roadmap 0048.3).</summary>
public static class PlaceLocationMapper
{
    private const string SourceBaseUrl = "https://www.openbible.info/geo/ancient/";

    /// <param name="place">Id and slug were checked against their patterns by the import, so they are safe in the URL.</param>
    /// <param name="candidates">Left out for a secure place: its location is not in question.</param>
    public static PlaceLocationResponse Build(GeoPlace place, IReadOnlyList<GeoPlaceCandidate> candidates) => new()
    {
        Certainty = place.Certainty,
        ModernName = place.ModernName,
        Longitude = place.Longitude,
        Latitude = place.Latitude,
        PointKind = place.PointKind,
        RadiusMeters = place.RadiusMeters,
        Candidates = place.Certainty == GeoCertainties.Secure
            ? []
            : candidates.OrderBy(c => c.Position).Select(c => new PlaceCandidateResponse { ModernName = c.ModernName, Score = c.Score }).ToList(),
        SourceUrl = $"{SourceBaseUrl}{place.Id}/{place.UrlSlug}",
    };
}
