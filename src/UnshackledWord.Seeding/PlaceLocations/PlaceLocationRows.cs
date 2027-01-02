using UnshackledWord.Application.Features.PlaceLocations;

namespace UnshackledWord.Seeding.PlaceLocations;

/// <summary>The rows of one import: only places with a match, and the verses in the counting of the reader.</summary>
public sealed record PlaceLocationRows(GeoImportCounts Counts, List<GeoPlace> Places, List<GeoPlaceCandidate> Candidates, List<GeoPlaceVerse> Verses,
    List<GeoPlace> DroppedPoints)
{
    public int CountOf(string certainty) => Places.Count(p => p.Certainty == certainty);

    /// <param name="matches">The certain pairs.</param>
    /// <param name="skips">All other pairs.</param>
    /// <param name="readerVerses">Reader verses by English verse; a verse without an entry is counted alike in both.</param>
    public static PlaceLocationRows Build(IReadOnlyList<PlaceMatch> matches, IReadOnlyList<PlaceSkip> skips, ILookup<int, int> readerVerses)
    {
        var places = new List<GeoPlace>();
        var candidates = new List<GeoPlaceCandidate>();
        var dropped = new List<GeoPlace>();
        foreach (var source in matches.Select(m => m.Place).DistinctBy(p => p.Id).OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            var location = LocationCertainty.Classify(source.Identifications);
            var place = new GeoPlace(source.Id, source.Name, source.UrlSlug, source.Type, location.Certainty, location.ModernName, location.Point?.Longitude,
                location.Point?.Latitude, location.Point?.Kind, location.Point?.RadiusMeters);
            places.Add(place);
            candidates.AddRange(LocationCertainty.Candidates(source.Identifications).Select((c, i) => new GeoPlaceCandidate(source.Id, i + 1, c.ModernName, c.Score)));
            if (location.PointDropped)
            {
                dropped.Add(place);
            }
        }

        // an English verse that spans two reader verses gives two rows
        var verses = matches
            .SelectMany(m => readerVerses[m.Verse].DefaultIfEmpty(m.Verse).Select(verse => new GeoPlaceVerse(m.Step.Strongs, verse, m.Verse, m.Place.Id)))
            .OrderBy(v => v.HebRefId).ThenBy(v => v.LxxRefId).ThenBy(v => v.StepStrongs, StringComparer.Ordinal)
            .ToList();

        int Skipped(PlaceSkipReason reason) => skips.Count(s => s.Reason == reason);
        var counts = new GeoImportCounts(matches.Count + skips.Count, matches.Count, Skipped(PlaceSkipReason.NoCandidate), Skipped(PlaceSkipReason.Contradiction),
            Skipped(PlaceSkipReason.VerseNotListed), Skipped(PlaceSkipReason.SeveralCandidates), Skipped(PlaceSkipReason.RivalClaim),
            Skipped(PlaceSkipReason.NameDiffers), dropped.Count);

        return new PlaceLocationRows(counts, places, candidates, verses, dropped);
    }
}
