using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Seeding.PlaceLocations;

namespace UnshackledWord.Tooling.SeedDb.Tests.PlaceLocations;

public class LocationCertaintyTests
{
    private static GeoIdentification At(int score, string name = "Tell", bool osm = false) =>
        new(score, name, new GeoPoint(35, 32, GeoPointKinds.Point, null, osm));

    private static readonly GeoIdentification Nowhere = new(900, null, null);

    [Theory]
    [InlineData(500, null, GeoCertainties.Secure)]
    [InlineData(499, null, GeoCertainties.Disputed)]
    [InlineData(800, 500, GeoCertainties.Secure)]
    [InlineData(800, 501, GeoCertainties.Disputed)]
    public void Secure_needs_score_and_lead(int best, int? next, string expected)
    {
        var location = LocationCertainty.Classify(next is { } score ? [At(score, "Other"), At(best)] : [At(best)]);

        location.Certainty.ShouldBe(expected);
        (location.Point is not null).ShouldBe(expected == GeoCertainties.Secure);
        (location.ModernName is not null).ShouldBe(expected == GeoCertainties.Secure);
    }

    [Fact]
    public void Without_a_point_at_the_best_identification_the_location_is_unknown()
    {
        LocationCertainty.Classify([]).Certainty.ShouldBe(GeoCertainties.Unknown);
        LocationCertainty.Classify([At(100), Nowhere]).Certainty.ShouldBe(GeoCertainties.Unknown);
    }

    [Fact]
    public void An_osm_point_is_dropped_and_the_modern_name_stays() =>
        LocationCertainty.Classify([At(1000, "Sarepta", osm: true)]).ShouldBe(new GeoLocation(GeoCertainties.Unknown, "Sarepta", null, PointDropped: true));

    // otherwise Judea would be "today: Jerusalem"; for a settlement and a search area the reader is told that the place lies in or near it
    [Theory]
    [InlineData(GeoPointKinds.Region, false, null)]
    [InlineData(GeoPointKinds.Point, false, null)]
    [InlineData(GeoPointKinds.Settlement, false, "Jerusalem")]
    [InlineData(GeoPointKinds.Center, false, "Jerusalem")]
    [InlineData(GeoPointKinds.Settlement, true, null)]
    public void A_location_the_place_only_lies_near_does_not_name_it(string kind, bool osm, string? expected)
    {
        var location = LocationCertainty.Classify([new GeoIdentification(900, "Jerusalem", new GeoPoint(35, 32, kind, null, osm), OnlyReference: true)]);

        location.Certainty.ShouldBe(osm ? GeoCertainties.Unknown : GeoCertainties.Secure);
        location.ModernName.ShouldBe(expected);
    }

    // no point would be stored anyway, and "unknown" would hide the candidates' dispute
    [Fact]
    public void A_disputed_place_with_an_osm_point_stays_disputed() =>
        LocationCertainty.Classify([At(400, osm: true)]).ShouldBe(new GeoLocation(GeoCertainties.Disputed, null, null));

    [Fact]
    public void Candidates_are_ranked_by_name_without_rejected_ones() =>
        LocationCertainty.Candidates([At(100, "A"), At(300, "B"), At(50, "B"), At(-5, "C"), Nowhere]).ShouldBe([("B", 300), ("A", 100)]);
}
