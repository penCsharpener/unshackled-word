using System.Data;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Transactions;
using Dapper;
using Npgsql;
using NSubstitute;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Application.Features.Lxx.Review;
using UnshackledWord.Application.Features.Speakers.AiRun;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Dashboard;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Dashboard;
using UnshackledWord.Infrastructure.Lxx;
using UnshackledWord.Infrastructure.Notes;
using UnshackledWord.Infrastructure.PrintLayouts;
using UnshackledWord.Infrastructure.Reading;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Speakers;
using UnshackledWord.Infrastructure.Speakers.AiRun;
using UnshackledWord.Infrastructure.TskCuration;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0046.3 and 0046.5 against a real Postgres. Point <c>UNSHACKLEDWORD_TEST_POSTGRES</c> at a COPY of the dev database, otherwise the tests
/// are skipped. Everything runs in a transaction that is rolled back.
/// </summary>
public class DashboardDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Berlin = "Europe/Berlin";
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var transaction = connection.BeginTransaction();

        await test(connection, transaction);

        transaction.Rollback();
    }

    private static async Task<int> NewUserAsync(IDbConnection c, IDbTransaction t)
    {
        var name = "dashboard-" + Guid.NewGuid().ToString("N");

        return await c.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = name }, t);
    }

    /// <summary>Ticks a range in one step (one <c>ReadAt</c>, as the app does) and then dates that step.</summary>
    private static async Task TickAsync(IDbConnection c, IDbTransaction t, int userId, int from, int to, DateTimeOffset at)
    {
        await ReadingRepository.MarkRangeAsync(c, t, userId, null, from, to, true, "Durchgang");
        await c.ExecuteAsync("""
            UPDATE "unshackled-word"."ReadingPassVerses" v
            SET "ReadAt" = @At
            FROM "unshackled-word"."ReadingPasses" p
            WHERE p."Id" = v."PassId" AND p."UserId" = @UserId AND v."HebRefId" BETWEEN @From AND @To
            """, new { At = at, UserId = userId, From = from, To = to }, t);
    }

    private static async Task<ActivityResponse> ActivityAsync(IDbConnection c, IDbTransaction t, int userId, DateTimeOffset now, string zone = Berlin)
    {
        var (today, days) = await ActivityRepository.GetDaysAsync(c, t, userId, zone, now);
        var passes = await ReadingRepository.ListPassesAsync(c, t, userId);

        return ActivityService.Build(today, days, passes.FirstOrDefault(p => p.IsActive));
    }

    [Fact]
    public async Task Activity_OfANewUser_ShouldBeAllZeros() => await WithTransactionAsync(async (c, t) =>
    {
        var activity = await ActivityAsync(c, t, await NewUserAsync(c, t), Now);

        activity.Today.ShouldBe(new DateOnly(2026, 3, 10));
        activity.Days.Count.ShouldBe(28);
        activity.Days[0].Date.ShouldBe(new DateOnly(2026, 2, 11));
        activity.Days[^1].Date.ShouldBe(activity.Today);
        activity.Days.ShouldAllBe(d => d.Verses == 0 && d.Reviews == 0);
        activity.CurrentStreak.ShouldBe(0);
        activity.LongestStreak.ShouldBe(0);
        activity.Pace.ShouldBeNull();
    });

    [Fact]
    public async Task Activity_ShouldLeaveABulkTickOutButCountItAsProgress() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        await TickAsync(c, t, user, 1001000, 1050999, Now);
        await TickAsync(c, t, user, 43003000, 43003999, Now.AddMinutes(-1));

        var activity = await ActivityAsync(c, t, user, Now);
        var pass = (await ReadingRepository.ListPassesAsync(c, t, user)).Single();

        activity.Days[^1].Verses.ShouldBe(36);
        activity.CurrentStreak.ShouldBe(1);
        pass.ReadVerses.ShouldBe(1533 + 36);
    });

    [Fact]
    public async Task Activity_ShouldUseTheLocalDayOfTheTimeZone() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        await TickAsync(c, t, user, 43003000, 43003999, new DateTimeOffset(2026, 3, 1, 23, 30, 0, TimeSpan.Zero));

        var berlin = await ActivityAsync(c, t, user, Now);
        var utc = await ActivityAsync(c, t, user, Now, "UTC");

        berlin.Days.Single(d => d.Verses > 0).Date.ShouldBe(new DateOnly(2026, 3, 2));
        utc.Days.Single(d => d.Verses > 0).Date.ShouldBe(new DateOnly(2026, 3, 1));
    });

    [Fact]
    public async Task Activity_ShouldUseTheLocalDayOfAnOutdatedZoneName() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        await TickAsync(c, t, user, 43003000, 43003999, new DateTimeOffset(2026, 3, 1, 19, 0, 0, TimeSpan.Zero));

        var india = await ActivityAsync(c, t, user, Now, "Asia/Calcutta");

        india.Days.Single(d => d.Verses > 0).Date.ShouldBe(new DateOnly(2026, 3, 2));
    });

    [Fact]
    public async Task Activity_ShouldCountOwnReviewsAndGivePaceAndStreak() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var other = await NewUserAsync(c, t);
        // Eight days of one chapter each, up to yesterday; today only a card review.
        for (var i = 1; i <= 8; i++)
        {
            await TickAsync(c, t, user, 43000000 + i * 1000, 43000999 + i * 1000, Now.AddDays(-i));
        }

        await TickAsync(c, t, other, 1001000, 1001999, Now);
        await c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."VocabReviewLog" ("UserId", "VocabEntryId", "QuizType", "IsCorrect", "ReviewedAt")
            VALUES (@UserId, 1, 'typing', TRUE, @At), (@UserId, 1, 'typing', FALSE, @At)
            """, new { UserId = user, At = Now }, t);

        var activity = await ActivityAsync(c, t, user, Now);

        activity.Days[^1].Verses.ShouldBe(0);
        activity.Days[^1].Reviews.ShouldBe(2);
        activity.CurrentStreak.ShouldBe(9);
        activity.LongestStreak.ShouldBe(9);
        var verses = activity.Days.Sum(d => d.Verses);
        activity.Pace.ShouldNotBeNull().VersesPerDay.ShouldBe(Math.Round(verses / 9.0, 1, MidpointRounding.AwayFromZero));
        TestContext.Current.TestOutputHelper?.WriteLine(Serialize(activity));
    });

    [Theory]
    [InlineData("Europe/Berlin", true)]
    [InlineData("UTC", true)]
    [InlineData("Europe/Nowhere", false)]
    [InlineData("europe/berlin", false)]
    [InlineData("Asia/Kolkata", true)]
    // the old names Chrome reports, unknown to the tz database of the Postgres image
    [InlineData("Africa/Asmera", true)]
    [InlineData("America/Buenos_Aires", true)]
    [InlineData("America/Catamarca", true)]
    [InlineData("America/Cordoba", true)]
    [InlineData("America/Godthab", true)]
    [InlineData("America/Indianapolis", true)]
    [InlineData("America/Jujuy", true)]
    [InlineData("America/Louisville", true)]
    [InlineData("America/Mendoza", true)]
    [InlineData("Asia/Calcutta", true)]
    [InlineData("Asia/Katmandu", true)]
    [InlineData("Asia/Rangoon", true)]
    [InlineData("Asia/Saigon", true)]
    [InlineData("Atlantic/Faeroe", true)]
    [InlineData("Europe/Kiev", true)]
    [InlineData("Pacific/Enderbury", true)]
    [InlineData("Pacific/Ponape", true)]
    [InlineData("Pacific/Truk", true)]
    public async Task TimeZoneExists_ShouldAskPostgres(string name, bool expected) => await WithTransactionAsync(async (c, t) =>
        (await ActivityRepository.TimeZoneExistsAsync(c, t, name)).ShouldBe(expected));

    /// <summary>
    /// The page's repository methods open their own connections, so this runs in an ambient transaction (rolled back, never completed) instead of an
    /// <see cref="IDbTransaction"/>: Npgsql hands the same enlisted connection to every open.
    /// </summary>
    [Fact]
    public async Task OpenCounts_ShouldEqualWhatThePagesShow()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
        var factory = new TestFactory(connectionString!);
        var counts = new OpenCountsRepository(factory);

        int user;
        int unit;
        using (var seeding = await factory.CreateDbConnectionAsync())
        {
            user = await NewUserAsync(seeding, null!);
            // A unit that is not yet open for any reason, so an open proposal adds exactly one.
            unit = await seeding.ExecuteScalarAsync<int>("""
                SELECT min(v."Id")
                FROM "unshackled-word"."LxxVerses" v
                WHERE 1=1
                    AND NOT EXISTS (SELECT 1
                                    FROM "unshackled-word"."LxxWordTags" t
                                        JOIN "unshackled-word"."LxxWords" w ON w."Id" = t."LxxWordId"
                                    WHERE w."LxxVerseId" = v."Id" AND t."Status" = 'proposed')
                    AND NOT EXISTS (SELECT 1
                                    FROM "unshackled-word"."AgentVerseProposals" p
                                    WHERE p."Language" = 'lxx' AND p."Status" = 'open' AND (p."Flags" ->> 'lxxVerseId')::int4 = v."Id")
                """);
        }

        var before = await counts.GetAsync();

        using (var seeding = await factory.CreateDbConnectionAsync())
        {
            await seeding.ExecuteAsync("""
                INSERT INTO "unshackled-word"."Notes" ("UserId", "Kind", "BibleBookId", "Chapter", "BodyMarkdown", "Visibility", "PublicState")
                VALUES (@UserId, 'chapter', 43, 3, 'open', 'public', 'pending')
                     , (@UserId, 'chapter', 43, 3, 'closed', 'public', 'approved');

                INSERT INTO "unshackled-word"."AgentRuns" ("CreatedByUserId", "AiUserId", "Profile", "Model", "PromptVersion", "BibleBookId", "FromHebRefId", "ToHebRefId", "Mode")
                VALUES (@UserId, @UserId, 'test', 'test', 'test', 43, 43003001, 43003001, 'redo');

                INSERT INTO "unshackled-word"."AgentPackages" ("RunId", "FromHebRefId", "ToHebRefId", "WordIdsHash", "LocalIdMap", "ExpiresAt")
                VALUES (currval(pg_get_serial_sequence('"unshackled-word"."AgentRuns"', 'Id'))::int4, 43003001, 43003001, 'test', '{}', now());

                INSERT INTO "unshackled-word"."AgentVerseProposals" ("RunId", "PackageId", "BibleBookId", "Chapter", "Verse", "Language", "Status", "Flags")
                SELECT k."RunId", k."Id", 43, 3, x.verse, x.language, x.status
                     , CASE WHEN x.language = 'lxx' THEN jsonb_build_object('lxxVerseId', @LxxVerseId) END
                FROM (VALUES (1, 'greek', 'open'), (2, 'greek', 'discarded'), (3, 'lxx', 'open'), (4, 'lxx', 'discarded')) AS x (verse, language, status)
                    , (SELECT "Id", "RunId" FROM "unshackled-word"."AgentPackages"
                       WHERE "RunId" = currval(pg_get_serial_sequence('"unshackled-word"."AgentRuns"', 'Id'))) k;

                INSERT INTO "unshackled-word"."SpeakerRunItems" ("BibleBookId", "Chapter", "FirstVerse", "Kind", "Words", "BaseHash", "State", "DecidedAt")
                VALUES (43, 3, 1, 'narrator', '[]', repeat('a', 64), 'pending', NULL)
                     , (43, 3, 2, 'narrator', '[]', repeat('a', 64), 'rejected', now());

                INSERT INTO "unshackled-word"."SpeakerTagProposals" ("BibleBookId", "Chapter", "FirstLxxRefId", "FirstPosition", "FirstOccurrence", "LastLxxRefId",
                    "LastPosition", "LastOccurrence", "BaseHash", "Words", "UserId", "State", "DecidedAt")
                VALUES (1, 1, 1001001, 1, 1, 1001001, 1, 1, repeat('a', 64), '[]', @UserId, 'pending', NULL)
                     , (1, 1, 1001001, 2, 1, 1001001, 2, 1, repeat('a', 64), '[]', @UserId, 'accepted', now());

                INSERT INTO "unshackled-word"."TskCurationProposals" ("SourceHebRefId", "TargetStartHebRefId", "UserId", "State", "DecidedAt")
                VALUES (43003016, 1001001, @UserId, 'pending', NULL)
                     , (43003016, 1001002, @UserId, 'rejected', now());

                INSERT INTO "unshackled-word"."PrintLayouts" ("Name", "FirstPage", "LastPage", "ColumnsPerPage", "LinesPerColumn", "ColumnWidthEm")
                VALUES ('dashboard-' || gen_random_uuid(), 1, 10, 2, 50, 20);

                INSERT INTO "unshackled-word"."PrintLayoutProposals" ("PrintLayoutId", "Page", "Desired", "UserId", "State", "DecidedAt")
                SELECT currval(pg_get_serial_sequence('"unshackled-word"."PrintLayouts"', 'Id'))::int4, x.page, '{}', @UserId, x.state, x.decided
                FROM (VALUES (1, 'pending', NULL::timestamptz), (2, 'rejected', now())) AS x (page, state, decided);
                """, new { UserId = user, LxxVerseId = unit });
        }

        var timer = Stopwatch.StartNew();
        var after = await counts.GetAsync();
        TestContext.Current.TestOutputHelper?.WriteLine($"open counts: {timer.ElapsedMilliseconds} ms {Serialize(after)}");

        after.Agent.ShouldBe(before.Agent + 2); // the Greek and the LXX proposal: "KI-Vorschläge" lists both
        after.Lxx.ShouldBe(before.Lxx + 1);
        after.Notes.ShouldBe(before.Notes + 1);
        after.Speakers.ShouldBe(before.Speakers + 2); // one of each of the two sources
        after.Tsk.ShouldBe(before.Tsk + 1);
        after.PrintLayouts.ShouldBe(before.PrintLayouts + 1);

        // The numbers of the pages' own repository methods.
        var runs = await new AgentRunRepository(factory).ListRunsAsync(50);
        var chapters = await new LxxReviewRepository(factory).GetChapterCountsAsync();
        var books = LxxReviewService.BuildBooks(chapters).Books;
        var userSpeakers = await new SpeakerProposalRepository(factory).ListAsync(0, 1);
        var aiSpeakers = await new SpeakerReviewRepository(factory).ListAsync(new SpeakerRunItemFilter("pending", null, null, null), 0, 1);

        after.Agent.ShouldBe(runs.Where(r => r.ProposedVerses > 0).Sum(r => r.OpenProposals));
        after.Lxx.ShouldBe(books.Sum(b => b.OpenUnits));
        after.Notes.ShouldBe((await new NoteRepository(factory).ListReviewAsync(user)).Pending.Count);
        after.Speakers.ShouldBe(userSpeakers.Pending + aiSpeakers.Total);
        after.Tsk.ShouldBe((await new TskCurationProposalRepository(factory).GetPendingAsync(1000)).Count);
        after.PrintLayouts.ShouldBe((await new PrintLayoutRepository(factory, Substitute.For<IAdminLogRepository>()).GetPendingProposalsAsync(1, 1)).Total);
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value,
        new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });

    private sealed class TestFactory(string connectionString) : IDbConnectionFactory
    {
        public IDbConnection DbConnection { get; set; } = new NpgsqlConnection(connectionString);

        public Task BulkInsertAsync<T>(string tableName, string[] columns, ICollection<T> dataList, Action<IBinaryImporter, T> mapping,
            CancellationToken token = default) => throw new NotSupportedException();

        public IDbConnection CreateDbConnection() => new NpgsqlConnection(connectionString);

        public async Task<IDbConnection> CreateDbConnectionAsync(CancellationToken token = default)
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(token);

            return connection;
        }

        public void Dispose() => DbConnection.Dispose();

        public ValueTask DisposeAsync()
        {
            DbConnection.Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
