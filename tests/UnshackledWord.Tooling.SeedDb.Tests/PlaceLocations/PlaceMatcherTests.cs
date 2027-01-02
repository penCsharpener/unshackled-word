using UnshackledWord.Seeding.PlaceLocations;

namespace UnshackledWord.Tooling.SeedDb.Tests.PlaceLocations;

public class PlaceMatcherTests
{
    private static StepPlace Step(string key, string openBibleName, params int[] verses) => new(key, key.Split('@')[0], openBibleName, "H" + key, verses);

    private static GeoAncientPlace Geo(string name, string[] stepNames, params int[] verses) => new("a:" + name, name, "slug", null, stepNames, verses.ToHashSet(), []);

    private static (string Place, int Verse)[] Matched(List<PlaceMatch> matches) => matches.Select(m => (m.Place.Name, m.Verse)).ToArray();

    [Fact]
    public void Abana_matches_by_its_step_name()
    {
        var (matches, skips) = PlaceMatcher.Match([Step("Abana@2Ki.5.12", "Abana", 12005012)], [Geo("Abana", ["Abana@2Ki.5.12"], 12005012)]);

        Matched(matches).ShouldBe([("Abana", 12005012)]);
        skips.ShouldBeEmpty();
    }

    // STEP has one place for the town in Asher and Cana in Galilee
    [Fact]
    public void Kanah_gets_Cana_in_John_2_and_nothing_in_Joshua_19()
    {
        var (matches, skips) = PlaceMatcher.Match(
            [Step("Kanah@Jos.19.28", "Cana", 6019028, 43002001, 43002011)],
            [Geo("Cana", ["Cana@Jos.19.28"], 43002001, 43002011), Geo("Kanah 2", ["Cana@Jos.19.28"], 6019028)]);

        Matched(matches).ShouldBe([("Cana", 43002001), ("Cana", 43002011)]);
        skips.ShouldHaveSingleItem().ShouldSatisfyAllConditions(s => s.Verse.ShouldBe(6019028), s => s.Reason.ShouldBe(PlaceSkipReason.VerseNotListed));
    }

    [Fact]
    public void Babylon_gets_one_place_per_verse()
    {
        string[] key = ["Babylon@2Ki.17.24-Rev"];
        var (matches, skips) = PlaceMatcher.Match(
            [Step("Babylon@2Ki.17.24", "Babylon", 12017024, 60005013, 66014008, 24050001)],
            [Geo("Babylon 1", key, 12017024, 24050001), Geo("Babylon 2", key, 60005013, 24050001), Geo("Babylon 3", key, 66014008)]);

        Matched(matches).ShouldBe([("Babylon 1", 12017024), ("Babylon 2", 60005013), ("Babylon 3", 66014008)]);
        skips.ShouldHaveSingleItem().Reason.ShouldBe(PlaceSkipReason.SeveralCandidates);
    }

    // Neither STEP's key nor its name leads to the dataset's "Moab 1"
    [Fact]
    public void Moab_is_joined_by_its_exception_for_the_listed_verses_only()
    {
        var (matches, skips) = PlaceMatcher.Match([Step("Moab@Gen.19.37b", "Moab", 1, 2)], [Geo("Moab 1", ["Moab@Gen.36.35"], 1)]);

        Matched(matches).ShouldBe([("Moab 1", 1)]);
        skips.ShouldHaveSingleItem().Reason.ShouldBe(PlaceSkipReason.VerseNotListed);
    }

    [Fact]
    public void Two_step_places_that_claim_one_place_in_a_verse_both_lose_it()
    {
        var (matches, skips) = PlaceMatcher.Match(
            [Step("Hazor@Jos.15.23", "Hazor", 6015023, 6015024), Step("Hazor@Jos.15.25", "Hazor", 6015023)],
            [Geo("Hazor", ["Hazor@Jos.15.23"], 6015023, 6015024)]);

        Matched(matches).ShouldBe([("Hazor", 6015024)]);
        skips.Select(s => s.Reason).ShouldBe([PlaceSkipReason.RivalClaim, PlaceSkipReason.RivalClaim]);
    }

    [Theory]
    [InlineData("Nebo_Mount@Deu.32.49", "Mount_Nebo", "Nebo", true)]
    [InlineData("Dan@Gen.14.14", "Dan_2", "Dan 1", true)]
    [InlineData("Beth-aven@Jos.7.2", "", "Beth Aven", true)]
    [InlineData("Ain@Jos.15.32", "Ain", "En-rimmon", false)]
    public void Names_may_differ_only_by_number_Mount_and_punctuation(string key, string openBibleName, string datasetName, bool agrees)
    {
        var (matches, skips) = PlaceMatcher.Match([Step(key, openBibleName, 1)], [Geo(datasetName, [key + "-Amo"], 1)]);

        matches.Count.ShouldBe(agrees ? 1 : 0);
        skips.Select(s => s.Reason).ShouldBe(agrees ? [] : [PlaceSkipReason.NameDiffers]);
    }

    [Fact]
    public void A_key_link_to_another_place_than_the_named_one_is_a_contradiction()
    {
        var (matches, skips) = PlaceMatcher.Match([Step("Merom@Jos.11.5", "Merom", 1, 2), Step("Ham@Gen.14.5", "Tel Ham", 3)],
            [Geo("Waters of Merom", ["Merom@Jos.11.5"], 1), Geo("Merom", [], 2)]);

        matches.ShouldBeEmpty();
        skips.Select(s => s.Reason).ShouldBe([PlaceSkipReason.Contradiction, PlaceSkipReason.Contradiction, PlaceSkipReason.NoCandidate]);
    }
}
