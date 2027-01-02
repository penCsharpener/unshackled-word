using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Seeding.PlaceLocations;

namespace UnshackledWord.Tooling.SeedDb.Tests.PlaceLocations;

public class GeoDatasetReaderTests
{
    private readonly List<string> _errors = [];

    private static string Modern(string id, string source, string extra = "") =>
        $$"""{"id":"{{id}}","friendly_id":"Site {{id}}",{{source}}"lonlat":"36.3,33.5"{{extra}}}""";

    private static string Ancient(string resolution, string id = "aea17b7", string slug = "abana") =>
        $$$"""{"id":"{{{id}}}","friendly_id":"Abana","url_slug":"{{{slug}}}","types":["river"],"linked_data":{"s3b25cf":{"id":"Abana@2Ki.5.12"}},"identifications":[{"score":{"time_total":1000},"resolutions":[{{{resolution}}}]}],"verses":[{"sort":"12005012"}]}""";

    private static string Resolution(string type = "point", string lonlat = "36.3,33.5", string extra = "") =>
        $$"""{"lonlat":"{{lonlat}}","lonlat_type":"{{type}}","modern_basis_id":"m39ac0b"{{extra}}}""";

    private List<GeoAncientPlace> Read(string modern, params string[] ancient) =>
        GeoDatasetReader.ReadAncient(ancient, GeoDatasetReader.ReadModern([modern], _errors), _errors);

    private const string Wikidata = """ "coordinates_source":{"type":"wikidata"}, """;

    [Fact]
    public void Reads_names_verses_and_the_point()
    {
        var place = Read(Modern("m39ac0b", Wikidata), Ancient(Resolution("representative point"))).ShouldHaveSingleItem();

        place.ShouldSatisfyAllConditions(
            p => p.Id.ShouldBe("aea17b7"),
            p => p.Type.ShouldBe("river"),
            p => p.StepNames.ShouldBe(["Abana@2Ki.5.12"]),
            p => p.Verses.ShouldBe([12005012]),
            p => p.Identifications.ShouldBe([new GeoIdentification(1000, "Site m39ac0b", new GeoPoint(36.3, 33.5, GeoPointKinds.Region, null, false))]));
        _errors.ShouldBeEmpty();
    }

    // ODbL: these points must not reach the database (roadmap 0048, risks); do not remove the cases when the import is simplified
    [Theory]
    [InlineData(""" "coordinates_source":{"type":"osm"}, """, "", "", true)]
    [InlineData(""" "coordinates_source":{"type":"representative_point_along_path"}, """, ""","geometry_credit":"osm" """, "", true)]
    [InlineData(""" "coordinates_source":{"type":"representative_point_in_region"}, """, "", ""","geojson_roles":{"precise":{"geometry_credit":"osm"}}""", true)]
    [InlineData("", "", ""","geojson_roles":{"precise":{"geometry_credit":"osm"}}""", true)]
    [InlineData(""" "coordinates_source":{"type":"representative_point_in_region"}, """, "", "", false)]
    [InlineData(""" "coordinates_source":{"type":"wikidata"}, """, ""","geometry_credit":"osm" """, "", false)]
    public void Marks_points_that_come_from_OpenStreetMap(string source, string modernExtra, string resolutionExtra, bool expected)
    {
        var place = Read(Modern("m39ac0b", source, modernExtra), Ancient(Resolution(extra: resolutionExtra))).ShouldHaveSingleItem();

        place.Identifications.ShouldHaveSingleItem().Point!.IsOpenStreetMap.ShouldBe(expected);
    }

    [Theory]
    [InlineData("point", "200.0,33.5")]
    [InlineData("point", "36.3,-91")]
    [InlineData("point", "NaN,33.5")]
    [InlineData("point", "36.3")]
    [InlineData("somewhere", "36.3,33.5")]
    public void A_bad_coordinate_or_unknown_kind_gives_no_point(string type, string lonlat)
    {
        var place = Read(Modern("m39ac0b", Wikidata), Ancient(Resolution(type, lonlat))).ShouldHaveSingleItem();

        place.Identifications.ShouldHaveSingleItem().Point.ShouldBeNull();
        _errors.ShouldHaveSingleItem();
    }

    // "Judea": the point of Jerusalem stands for the region around it
    [Fact]
    public void A_modifier_says_that_the_modern_location_is_not_the_place_itself() =>
        Read(Modern("m39ac0b", Wikidata), Ancient(Resolution("representative point", extra: ""","modifier":">" """)))
            .ShouldHaveSingleItem().Identifications.ShouldHaveSingleItem().OnlyReference.ShouldBeTrue();

    [Fact]
    public void Broken_lines_and_unsafe_ids_are_reported_and_skipped()
    {
        var places = Read(Modern("m39ac0b", Wikidata),
            "{broken", Ancient(Resolution(), id: "x\\\" onclick"), Ancient(Resolution(), slug: "../evil"), Ancient(Resolution()));

        places.ShouldHaveSingleItem().Id.ShouldBe("aea17b7");
        _errors.Count.ShouldBe(3);
    }

    [Fact]
    public void A_location_that_is_missing_gives_no_point()
    {
        var place = Read(Modern("m000000", Wikidata), Ancient(Resolution())).ShouldHaveSingleItem();

        place.Identifications.ShouldBe([new GeoIdentification(1000, null, null)]);
        _errors.ShouldHaveSingleItem();
    }
}
