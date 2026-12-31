using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Dashboard;

namespace UnshackledWord.Infrastructure.Dashboard;

/// <summary>
/// Activity per local day (roadmap 0046.5), derived from <c>ReadingPassVerses</c> and <c>VocabReviewLog</c>. A bulk tick (one <c>PassId</c> and
/// <c>ReadAt</c> over more than one chapter) is progress, not activity, and is left out.
/// </summary>
public sealed class ActivityRepository : IActivityRepository
{
    private readonly IDbConnectionFactory _factory;

    public ActivityRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<bool> TimeZoneExistsAsync(string timeZone, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await TimeZoneExistsAsync(connection, null, timeZone, token);
    }

    public async Task<(DateOnly Today, IReadOnlyList<ActivityDayRecord> Days)> GetDaysAsync(int userId, string timeZone, DateTimeOffset now,
        CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetDaysAsync(connection, null, userId, timeZone, now, token);
    }

    public static Task<bool> TimeZoneExistsAsync(IDbConnection connection, IDbTransaction? transaction, string timeZone, CancellationToken token = default) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1
                           FROM pg_timezone_names
                           WHERE name = @TimeZone)
            """, new { TimeZone = PostgresTimeZone.CurrentName(timeZone) }, transaction, cancellationToken: token));

    public static async Task<(DateOnly Today, IReadOnlyList<ActivityDayRecord> Days)> GetDaysAsync(IDbConnection connection, IDbTransaction? transaction,
        int userId, string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        // Days travel as the number of days since 0001-01-01 (DateOnly.DayNumber).
        const string sql = """
                           SELECT ((@Now AT TIME ZONE @TimeZone)::date - DATE '0001-01-01')::int4;

                           WITH own AS (
                               SELECT v."PassId"
                                    , v."HebRefId"
                                    , v."ReadAt"
                                    , p."IsActive"
                               FROM "unshackled-word"."ReadingPassVerses" v
                                   JOIN "unshackled-word"."ReadingPasses" p ON p."Id" = v."PassId"
                               WHERE 1=1
                                   AND p."UserId" = @UserId
                           ), bulk AS (
                               SELECT "PassId"
                                    , "ReadAt"
                               FROM own
                               GROUP BY "PassId"
                                      , "ReadAt"
                               HAVING min("HebRefId" / 1000) <> max("HebRefId" / 1000)
                           ), verses AS (
                               SELECT (o."ReadAt" AT TIME ZONE @TimeZone)::date AS "Day"
                                    , count(DISTINCT o."HebRefId")::int4 AS "Verses"
                                    , (count(DISTINCT o."HebRefId") FILTER (WHERE o."IsActive"))::int4 AS "ActiveVerses"
                               FROM own o
                               WHERE 1=1
                                   AND NOT EXISTS (SELECT 1
                                                   FROM bulk b
                                                   WHERE b."PassId" = o."PassId" AND b."ReadAt" = o."ReadAt")
                               GROUP BY 1
                           ), reviews AS (
                               SELECT (r."ReviewedAt" AT TIME ZONE @TimeZone)::date AS "Day"
                                    , count(*)::int4 AS "Reviews"
                               FROM "unshackled-word"."VocabReviewLog" r
                               WHERE 1=1
                                   AND r."UserId" = @UserId
                               GROUP BY 1
                           )
                           SELECT (COALESCE(v."Day", r."Day") - DATE '0001-01-01')::int4 AS "DayNumber"
                                , COALESCE(v."Verses", 0) AS "Verses"
                                , COALESCE(v."ActiveVerses", 0) AS "ActiveVerses"
                                , COALESCE(r."Reviews", 0) AS "Reviews"
                           FROM verses v
                               FULL JOIN reviews r ON r."Day" = v."Day"
                           WHERE 1=1
                               AND COALESCE(v."Day", r."Day") <= (@Now AT TIME ZONE @TimeZone)::date
                           ORDER BY 1
                           """;

        using var multi = await connection.QueryMultipleAsync(new CommandDefinition(sql,
            new { UserId = userId, TimeZone = PostgresTimeZone.CurrentName(timeZone), Now = now.ToUniversalTime() }, transaction, cancellationToken: token));
        var today = DateOnly.FromDayNumber(await multi.ReadSingleAsync<int>());
        var days = (await multi.ReadAsync<(int DayNumber, int Verses, int ActiveVerses, int Reviews)>())
            .Select(d => new ActivityDayRecord(DateOnly.FromDayNumber(d.DayNumber), d.Verses, d.ActiveVerses, d.Reviews))
            .ToList();

        return (today, days);
    }
}
