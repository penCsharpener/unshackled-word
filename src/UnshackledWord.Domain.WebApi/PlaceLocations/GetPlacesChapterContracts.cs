namespace UnshackledWord.Domain.WebApi.PlaceLocations;

/// <summary><c>GET api/places/chapter/{bibleBookId}/{chapter}</c> (roadmap 0048.5): Elberfelder counting, books 1..66; 404 for any other book.</summary>
public sealed class GetPlacesChapterRequest
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
}

/// <summary>The places of one chapter that have a certain match in the dataset, in the order of their first verse.</summary>
public sealed class GetPlacesChapterResponse
{
    public int BibleBookId { get; set; }
    public int Chapter { get; set; }
    public List<ChapterPlaceResponse> Places { get; set; } = [];
}

public sealed class ChapterPlaceResponse
{
    /// <summary>Id of the place in the OpenBible.info dataset.</summary>
    public string Id { get; set; } = default!;

    /// <summary>English name; the number the dataset adds to places of one name stays only when the chapter has several of them.</summary>
    public string Name { get; set; } = default!;

    /// <summary>Verse numbers in the reader's counting, ascending.</summary>
    public List<int> Verses { get; set; } = [];

    public PlaceLocationResponse Location { get; set; } = default!;
}
