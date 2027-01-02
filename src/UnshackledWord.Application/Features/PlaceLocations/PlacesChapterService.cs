using System.Text.RegularExpressions;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Domain.Models.BibleStructure;
using UnshackledWord.Domain.WebApi.PlaceLocations;

namespace UnshackledWord.Application.Features.PlaceLocations;

/// <summary>The places of one chapter for the study tool "Orte" (roadmap 0048.5).</summary>
public interface IPlacesChapterService
{
    /// <summary>Null for a book outside 1..66; no places when the chapter has none or nothing is imported.</summary>
    Task<GetPlacesChapterResponse?> GetChapterAsync(int bibleBookId, int chapter, CancellationToken token = default);
}

/// <inheritdoc cref="IPlacesChapterService"/>
public sealed partial class PlacesChapterService : IPlacesChapterService
{
    private readonly IGeoPlaceRepository _places;

    public PlacesChapterService(IGeoPlaceRepository places)
    {
        _places = places;
    }

    public async Task<GetPlacesChapterResponse?> GetChapterAsync(int bibleBookId, int chapter, CancellationToken token = default)
    {
        if (!BibleBook.AllBooks.ContainsKey(bibleBookId))
        {
            return null;
        }

        var (from, to) = RevisionSql.ChapterRange(bibleBookId, chapter);
        var rows = await _places.GetPlacesOfRangeAsync(from, to, token);

        var candidates = rows.Candidates.ToLookup(c => c.GeoPlaceId);
        var verses = rows.Verses.ToLookup(v => v.GeoPlaceId, v => v.HebRefId % 1000);
        var sharedNames = rows.Places.GroupBy(p => PlainName(p.Name)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();

        return new GetPlacesChapterResponse
        {
            BibleBookId = bibleBookId,
            Chapter = chapter,
            Places = rows.Places
                .Select(p => new ChapterPlaceResponse
                {
                    Id = p.Id,
                    Name = sharedNames.Contains(PlainName(p.Name)) ? p.Name : PlainName(p.Name),
                    // Several STEP places or English verses can put one dataset place on the same reader verse.
                    Verses = verses[p.Id].Distinct().Order().ToList(),
                    Location = PlaceLocationMapper.Build(p, candidates[p.Id].ToList()),
                })
                .OrderBy(p => p.Verses[0])
                .ThenBy(p => p.Name, StringComparer.Ordinal)
                .ToList(),
        };
    }

    private static string PlainName(string name) => TrailingNumber().Replace(name, "");

    [GeneratedRegex(@" \d+$")]
    private static partial Regex TrailingNumber();
}
