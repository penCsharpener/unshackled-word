using UnshackledWord.Application.Features.PlaceLocations;

namespace UnshackledWord.Application.Tests.Features;

/// <summary>Roadmap 0048.5: the places of a chapter for the study tool "Orte".</summary>
public class PlacesChapterServiceTests
{
    private readonly IGeoPlaceRepository _repository = Substitute.For<IGeoPlaceRepository>();

    private static GeoPlace Place(string id, string name, string certainty = GeoCertainties.Secure) =>
        new(id, name, name.ToLowerInvariant().Replace(' ', '-'), null, certainty, null, null, null, null, null);

    private static GeoPlaceVerse Verse(string id, int hebRefId, int lxxRefId, string strongs = "H0001") => new(strongs, hebRefId, lxxRefId, id);

    private void Returns(GeoPlace[] places, GeoPlaceCandidate[] candidates, GeoPlaceVerse[] verses) =>
        _repository.GetPlacesOfRangeAsync(1032000, 1032999, Arg.Any<CancellationToken>()).Returns(new GeoPlaceRows(places, candidates, verses));

    [Fact]
    public async Task Gives_each_place_once_with_its_reader_verses_in_order_of_the_first()
    {
        Returns([Place("a1", "Jabbok"), Place("a2", "Mahanaim")], [],
            [Verse("a1", 1032023, 1032022), Verse("a1", 1032004, 1032003), Verse("a1", 1032004, 1032003, "H0002"), Verse("a2", 1032003, 1032002)]);

        var response = await new PlacesChapterService(_repository).GetChapterAsync(1, 32, TestContext.Current.CancellationToken);

        response!.Places.Select(p => p.Id).ShouldBe(["a2", "a1"]);
        response.Places[1].Verses.ShouldBe([4, 23]);
        response.Places[0].Location.SourceUrl.ShouldBe("https://www.openbible.info/geo/ancient/a2/mahanaim");
    }

    [Fact]
    public async Task Keeps_the_number_of_a_name_only_when_the_chapter_has_it_twice()
    {
        Returns([Place("a1", "Gilead 1"), Place("a2", "Antioch 1"), Place("a3", "Antioch 2")], [],
            [Verse("a1", 1032001, 1032001), Verse("a2", 1032002, 1032002), Verse("a3", 1032003, 1032003)]);

        var response = await new PlacesChapterService(_repository).GetChapterAsync(1, 32, TestContext.Current.CancellationToken);

        response!.Places.Select(p => p.Name).ShouldBe(["Gilead", "Antioch 1", "Antioch 2"]);
    }

    [Fact]
    public async Task Gives_each_place_its_own_candidates()
    {
        Returns([Place("a1", "Edom", GeoCertainties.Disputed), Place("a2", "Seir", GeoCertainties.Disputed)], [new("a2", 2, "B", 100), new("a2", 1, "A", 400)],
            [Verse("a1", 1032004, 1032003), Verse("a2", 1032004, 1032003)]);

        var response = await new PlacesChapterService(_repository).GetChapterAsync(1, 32, TestContext.Current.CancellationToken);

        response!.Places[0].Location.Candidates.ShouldBeEmpty();
        response.Places[1].Location.Candidates.Select(c => c.ModernName).ShouldBe(["A", "B"]);
    }

    [Fact]
    public async Task Knows_no_book_outside_the_canon() =>
        (await new PlacesChapterService(_repository).GetChapterAsync(67, 1, TestContext.Current.CancellationToken)).ShouldBeNull();
}
