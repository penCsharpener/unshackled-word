using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PlaceLocations;

namespace UnshackledWord.Infrastructure.PlaceLocations;

/// <summary>See <see cref="IGeoPlaceRepository"/>.</summary>
public sealed class GeoPlaceRepository : IGeoPlaceRepository
{
    private readonly IDbConnectionFactory _factory;

    public GeoPlaceRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<GeoImportKey?> GetLastImportAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT "Commit"
                                , "StepFileHash"
                                , "RuleVersion"
                           FROM "unshackled-word"."GeoImports"
                           ORDER BY "Id" DESC
                           LIMIT 1
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        return await connection.QuerySingleOrDefaultAsync<GeoImportKey>(new CommandDefinition(sql, cancellationToken: token));
    }

    public async Task<ILookup<int, int>> GetReaderVersesAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT "LxxRefId"
                                , "HebRefId"
                           FROM "unshackled-word"."BibleVerseCountingMapping"
                           ORDER BY "LxxRefId", "HebRefId"
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<(int LxxRefId, int HebRefId)>(new CommandDefinition(sql, cancellationToken: token));
        return rows.ToLookup(r => r.LxxRefId, r => r.HebRefId);
    }

    public async Task ReplaceAsync(GeoImportKey key, GeoImportCounts counts, IReadOnlyList<GeoPlace> places, IReadOnlyList<GeoPlaceCandidate> candidates,
        IReadOnlyList<GeoPlaceVerse> verses, CancellationToken token = default)
    {
        const string truncate = """
                                TRUNCATE "unshackled-word"."GeoPlaceVerses", "unshackled-word"."GeoPlaceCandidates", "unshackled-word"."GeoPlaces"
                                """;
        const string insertPlaces = """
                                    INSERT INTO "unshackled-word"."GeoPlaces" ("Id", "Name", "UrlSlug", "Type", "Certainty", "ModernName", "Longitude", "Latitude",
                                                                               "PointKind", "RadiusMeters")
                                    SELECT *
                                    FROM unnest(@Ids::text[], @Names::text[], @UrlSlugs::text[], @Types::text[], @Certainties::text[], @ModernNames::text[],
                                                @Longitudes::float8[], @Latitudes::float8[], @PointKinds::text[], @RadiusMeters::int4[])
                                    """;
        const string insertCandidates = """
                                        INSERT INTO "unshackled-word"."GeoPlaceCandidates" ("GeoPlaceId", "Position", "ModernName", "Score")
                                        SELECT *
                                        FROM unnest(@GeoPlaceIds::text[], @Positions::int4[], @ModernNames::text[], @Scores::int4[])
                                        """;
        const string insertVerses = """
                                    INSERT INTO "unshackled-word"."GeoPlaceVerses" ("StepStrongs", "HebRefId", "LxxRefId", "GeoPlaceId")
                                    SELECT *
                                    FROM unnest(@StepStrongs::text[], @HebRefIds::int4[], @LxxRefIds::int4[], @GeoPlaceIds::text[])
                                    """;
        const string insertImport = """
                                    INSERT INTO "unshackled-word"."GeoImports" ("Commit", "StepFileHash", "RuleVersion", "Pairs", "Matches", "SkippedNoCandidate",
                                                                                "SkippedContradiction", "SkippedVerseNotListed", "SkippedSeveralCandidates",
                                                                                "SkippedRivalClaim", "SkippedNameDiffers", "PointsDropped")
                                    VALUES (@Commit, @StepFileHash, @RuleVersion, @Pairs, @Matches, @SkippedNoCandidate,
                                            @SkippedContradiction, @SkippedVerseNotListed, @SkippedSeveralCandidates,
                                            @SkippedRivalClaim, @SkippedNameDiffers, @PointsDropped)
                                    """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await connection.ExecuteAsync(new CommandDefinition(truncate, null, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(insertPlaces, new
        {
            Ids = places.Select(p => p.Id).ToArray(),
            Names = places.Select(p => p.Name).ToArray(),
            UrlSlugs = places.Select(p => p.UrlSlug).ToArray(),
            Types = places.Select(p => p.Type).ToArray(),
            Certainties = places.Select(p => p.Certainty).ToArray(),
            ModernNames = places.Select(p => p.ModernName).ToArray(),
            Longitudes = places.Select(p => p.Longitude).ToArray(),
            Latitudes = places.Select(p => p.Latitude).ToArray(),
            PointKinds = places.Select(p => p.PointKind).ToArray(),
            RadiusMeters = places.Select(p => p.RadiusMeters).ToArray(),
        }, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(insertCandidates, new
        {
            GeoPlaceIds = candidates.Select(c => c.GeoPlaceId).ToArray(),
            Positions = candidates.Select(c => c.Position).ToArray(),
            ModernNames = candidates.Select(c => c.ModernName).ToArray(),
            Scores = candidates.Select(c => c.Score).ToArray(),
        }, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(insertVerses, new
        {
            StepStrongs = verses.Select(v => v.StepStrongs).ToArray(),
            HebRefIds = verses.Select(v => v.HebRefId).ToArray(),
            LxxRefIds = verses.Select(v => v.LxxRefId).ToArray(),
            GeoPlaceIds = verses.Select(v => v.GeoPlaceId).ToArray(),
        }, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(insertImport, new
        {
            key.Commit,
            key.StepFileHash,
            key.RuleVersion,
            counts.Pairs,
            counts.Matches,
            counts.SkippedNoCandidate,
            counts.SkippedContradiction,
            counts.SkippedVerseNotListed,
            counts.SkippedSeveralCandidates,
            counts.SkippedRivalClaim,
            counts.SkippedNameDiffers,
            counts.PointsDropped,
        }, transaction, cancellationToken: token));

        transaction.Commit();
    }

    public async Task<IReadOnlyList<GeoPlace>> GetPlacesOfVerseAsync(string stepStrongs, int hebRefId, CancellationToken token = default)
    {
        // An English verse pair can put two rows of one place on a reader verse, hence IN instead of a join.
        const string sql = """
                           SELECT p."Id"
                                , p."Name"
                                , p."UrlSlug"
                                , p."Type"
                                , p."Certainty"
                                , p."ModernName"
                                , p."Longitude"
                                , p."Latitude"
                                , p."PointKind"
                                , p."RadiusMeters"
                           FROM "unshackled-word"."GeoPlaces" p
                           WHERE 1=1
                               AND p."Id" IN (SELECT v."GeoPlaceId"
                                              FROM "unshackled-word"."GeoPlaceVerses" v
                                              WHERE 1=1
                                                  AND v."StepStrongs" = @StepStrongs
                                                  AND v."HebRefId" = @HebRefId)
                           ORDER BY p."Id"
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<GeoPlace>(new CommandDefinition(sql, new { StepStrongs = stepStrongs, HebRefId = hebRefId }, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<GeoPlaceCandidate>> GetCandidatesAsync(string geoPlaceId, CancellationToken token = default)
    {
        const string sql = """
                           SELECT "GeoPlaceId"
                                , "Position"
                                , "ModernName"
                                , "Score"
                           FROM "unshackled-word"."GeoPlaceCandidates"
                           WHERE 1=1
                               AND "GeoPlaceId" = @GeoPlaceId
                           ORDER BY "Position"
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        var rows = await connection.QueryAsync<GeoPlaceCandidate>(new CommandDefinition(sql, new { GeoPlaceId = geoPlaceId }, cancellationToken: token));
        return rows.AsList();
    }

    public async Task<GeoPlaceRows> GetPlacesOfRangeAsync(int fromHebRefId, int toHebRefId, CancellationToken token = default)
    {
        const string sql = """
                           SELECT p."Id"
                                , p."Name"
                                , p."UrlSlug"
                                , p."Type"
                                , p."Certainty"
                                , p."ModernName"
                                , p."Longitude"
                                , p."Latitude"
                                , p."PointKind"
                                , p."RadiusMeters"
                           FROM "unshackled-word"."GeoPlaces" p
                           WHERE 1=1
                               AND p."Id" IN (SELECT v."GeoPlaceId"
                                              FROM "unshackled-word"."GeoPlaceVerses" v
                                              WHERE 1=1
                                                  AND v."HebRefId" BETWEEN @From AND @To);

                           SELECT c."GeoPlaceId"
                                , c."Position"
                                , c."ModernName"
                                , c."Score"
                           FROM "unshackled-word"."GeoPlaceCandidates" c
                           WHERE 1=1
                               AND c."GeoPlaceId" IN (SELECT v."GeoPlaceId"
                                                      FROM "unshackled-word"."GeoPlaceVerses" v
                                                      WHERE 1=1
                                                          AND v."HebRefId" BETWEEN @From AND @To);

                           SELECT v."StepStrongs"
                                , v."HebRefId"
                                , v."LxxRefId"
                                , v."GeoPlaceId"
                           FROM "unshackled-word"."GeoPlaceVerses" v
                           WHERE 1=1
                               AND v."HebRefId" BETWEEN @From AND @To;
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var reader = await connection.QueryMultipleAsync(new CommandDefinition(sql, new { From = fromHebRefId, To = toHebRefId }, cancellationToken: token));
        var places = (await reader.ReadAsync<GeoPlace>()).AsList();
        var candidates = (await reader.ReadAsync<GeoPlaceCandidate>()).AsList();
        var verses = (await reader.ReadAsync<GeoPlaceVerse>()).AsList();
        return new GeoPlaceRows(places, candidates, verses);
    }
}
