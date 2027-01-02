namespace UnshackledWord.Application.Features.PlaceLocations;

/// <summary>What the dataset says about the location of a place (<c>GeoPlaces.Certainty</c>).</summary>
public static class GeoCertainties
{
    public const string Secure = "secure";
    public const string Disputed = "disputed";
    public const string Unknown = "unknown";
}

/// <summary>What a coordinate stands for (<c>GeoPlaces.PointKind</c>).</summary>
public static class GeoPointKinds
{
    public const string Point = "point";

    /// <summary>Somewhere in this settlement.</summary>
    public const string Settlement = "settlement";

    /// <summary>The centre of a search area.</summary>
    public const string Center = "center";

    /// <summary>A representative point of a region or river.</summary>
    public const string Region = "region";
}

/// <summary>One row of <c>GeoPlaces</c>; the point is set only for a secure place.</summary>
public sealed record GeoPlace(string Id, string Name, string UrlSlug, string? Type, string Certainty, string? ModernName, double? Longitude, double? Latitude,
    string? PointKind, int? RadiusMeters);

/// <summary>One row of <c>GeoPlaceCandidates</c>; <see cref="Position"/> counts from 1, best first.</summary>
public sealed record GeoPlaceCandidate(string GeoPlaceId, int Position, string ModernName, int Score);

/// <summary>One row of <c>GeoPlaceVerses</c>.</summary>
public sealed record GeoPlaceVerse(string StepStrongs, int HebRefId, int LxxRefId, string GeoPlaceId);

/// <summary>The dataset places of a range of verses, with the verses of that range only.</summary>
public sealed record GeoPlaceRows(IReadOnlyList<GeoPlace> Places, IReadOnlyList<GeoPlaceCandidate> Candidates, IReadOnlyList<GeoPlaceVerse> Verses);

/// <summary>What an import was made from; an import with the same key would give the same rows.</summary>
public sealed record GeoImportKey(string Commit, string StepFileHash, int RuleVersion);

/// <summary>The counts of an import, in pairs of STEP place and verse; <see cref="PointsDropped"/> counts places.</summary>
public sealed record GeoImportCounts(int Pairs, int Matches, int SkippedNoCandidate, int SkippedContradiction, int SkippedVerseNotListed,
    int SkippedSeveralCandidates, int SkippedRivalClaim, int SkippedNameDiffers, int PointsDropped);

/// <summary>Dapper access for the place locations (migration 0096, roadmap 0048): the import and the reads of the study tools.</summary>
public interface IGeoPlaceRepository
{
    /// <summary>The key of the last import, null before the first one.</summary>
    Task<GeoImportKey?> GetLastImportAsync(CancellationToken token = default);

    /// <summary>The verses in the reader's counting for every verse in English counting; empty before the Elberfelder text was imported.</summary>
    Task<ILookup<int, int>> GetReaderVersesAsync(CancellationToken token = default);

    /// <summary>Replaces all places, candidates and verses and adds the import row, in one transaction.</summary>
    Task ReplaceAsync(GeoImportKey key, GeoImportCounts counts, IReadOnlyList<GeoPlace> places, IReadOnlyList<GeoPlaceCandidate> candidates,
        IReadOnlyList<GeoPlaceVerse> verses, CancellationToken token = default);

    /// <summary>The dataset places a STEP place is in one verse (reader counting); empty without a match.</summary>
    Task<IReadOnlyList<GeoPlace>> GetPlacesOfVerseAsync(string stepStrongs, int hebRefId, CancellationToken token = default);

    /// <summary>The proposed locations of a dataset place, best first.</summary>
    Task<IReadOnlyList<GeoPlaceCandidate>> GetCandidatesAsync(string geoPlaceId, CancellationToken token = default);

    /// <summary>All places from one verse to another (reader counting, both included).</summary>
    Task<GeoPlaceRows> GetPlacesOfRangeAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default);
}
