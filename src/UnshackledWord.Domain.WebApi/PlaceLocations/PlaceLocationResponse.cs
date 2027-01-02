namespace UnshackledWord.Domain.WebApi.PlaceLocations;

/// <summary>Where a Bible place lies in one verse, by OpenBible.info (CC BY 4.0, roadmap 0048).</summary>
public sealed class PlaceLocationResponse
{
    /// <summary>secure, disputed or unknown.</summary>
    public string Certainty { get; set; } = default!;

    /// <summary>
    /// Today's name; for <c>settlement</c> the settlement the place lies in, for <c>center</c> the middle of the search area. Also set for an unknown place
    /// whose point could not be taken over. Absent for a secure place whose point only stands for a region (Judea) or an approximate location.
    /// </summary>
    public string? ModernName { get; set; }

    /// <summary>Only for a secure place, together with <see cref="Latitude"/> and <see cref="PointKind"/>.</summary>
    public double? Longitude { get; set; }

    public double? Latitude { get; set; }

    /// <summary>point, settlement (somewhere in it), center (of a search area) or region (representative point of a region or river).</summary>
    public string? PointKind { get; set; }

    /// <summary>Radius of the search area around the point.</summary>
    public int? RadiusMeters { get; set; }

    /// <summary>Proposed locations, best first; empty for a secure place.</summary>
    public List<PlaceCandidateResponse> Candidates { get; set; } = [];

    /// <summary>The page of the place on openbible.info.</summary>
    public string SourceUrl { get; set; } = default!;
}

public sealed class PlaceCandidateResponse
{
    public string ModernName { get; set; } = default!;

    /// <summary>Confidence of the dataset from 0 to 1000.</summary>
    public int Score { get; set; }
}
