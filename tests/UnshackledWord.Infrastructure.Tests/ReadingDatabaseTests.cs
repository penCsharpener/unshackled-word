using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Infrastructure.Reading;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0038.1: <see cref="ReadingRepository"/> and migration 0074 against a real Postgres. Point <c>UNSHACKLEDWORD_TEST_POSTGRES</c> at a COPY of the
/// dev database (never the dev database itself), otherwise the tests are skipped.
/// </summary>
public class ReadingDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Prefix = "Durchgang";
    private const int John3 = 43003000;

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        return connection;
    }

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, Task> test)
    {
        using var connection = await OpenAsync();
        using var transaction = connection.BeginTransaction();

        await test(connection, transaction);

        transaction.Rollback();
    }

    private static async Task<int> NewUserAsync(IDbConnection c, IDbTransaction? t)
    {
        var name = "reading-" + Guid.NewGuid().ToString("N");

        return await c.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = name }, t);
    }

    private static int[] Verses(int from, int to) => [.. Enumerable.Range(John3 + from, to - from + 1)];

    private static Task<ReadingMarkResult> MarkAsync(IDbConnection c, IDbTransaction t, int userId, int[] verses, bool read = true, int? passId = null) =>
        ReadingRepository.MarkAsync(c, t, userId, passId, verses, read, Prefix);

    private static Task<ReadingChapter?> GetAsync(IDbConnection c, IDbTransaction t, int userId, int? passId = null) =>
        ReadingRepository.GetChapterAsync(c, t, userId, passId, John3, John3 + 999);

    [Fact]
    public async Task Mark_ShouldCreateTheFirstReadThroughAndBeIdempotent() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        (await GetAsync(c, t, user))!.PassId.ShouldBeNull();

        var first = await MarkAsync(c, t, user, Verses(1, 5));
        var again = await MarkAsync(c, t, user, Verses(4, 6));

        first.ChangedHebRefIds.ShouldBe(Verses(1, 5), ignoreOrder: true);
        again.ChangedHebRefIds.ShouldBe(Verses(6, 6));
        again.PassId.ShouldBe(first.PassId);
        var chapter = (await GetAsync(c, t, user))!;
        chapter.PassName.ShouldBe("Durchgang 1");
        chapter.HebRefIds.ShouldBe(Verses(1, 6));
    });

    [Fact]
    public async Task Unmark_ShouldReturnOnlyVersesThatWereRead_AndNeverCreateAReadThrough() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var nothing = await MarkAsync(c, t, user, Verses(1, 3), read: false);
        nothing.PassId.ShouldBeNull();
        nothing.ChangedHebRefIds.ShouldBeEmpty();

        await MarkAsync(c, t, user, Verses(1, 3));
        var undone = await MarkAsync(c, t, user, Verses(3, 8), read: false);

        undone.ChangedHebRefIds.ShouldBe(Verses(3, 3));
        (await GetAsync(c, t, user))!.HebRefIds.ShouldBe(Verses(1, 2));
    });

    [Fact]
    public async Task Mark_ShouldWriteNothing_WhenOneVerseIsUnknown() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);

        var result = await MarkAsync(c, t, user, Verses(35, 37));

        result.Status.ShouldBe(ReadingStatus.UnknownVerse);
        (await GetAsync(c, t, user))!.PassId.ShouldBeNull();
    });

    [Fact]
    public async Task ReadThroughOfAnotherUser_ShouldBeInvisibleAndUnchangeable() => await WithTransactionAsync(async (c, t) =>
    {
        var owner = await NewUserAsync(c, t);
        var stranger = await NewUserAsync(c, t);
        var pass = (await MarkAsync(c, t, owner, Verses(1, 5))).PassId;

        (await GetAsync(c, t, stranger, pass)).ShouldBeNull();
        (await MarkAsync(c, t, stranger, Verses(1, 5), read: false, passId: pass)).Status.ShouldBe(ReadingStatus.PassNotFound);
        (await GetAsync(c, t, owner))!.HebRefIds.Count.ShouldBe(5);
    });

    [Fact]
    public async Task Mark_ShouldUseTheGivenReadThrough_AndRefuseAFinishedOne() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var old = (await MarkAsync(c, t, user, Verses(1, 1))).PassId;
        await c.ExecuteAsync("""UPDATE "unshackled-word"."ReadingPasses" SET "IsActive" = false WHERE "Id" = @Id""", new { Id = old }, t);
        var active = (await MarkAsync(c, t, user, Verses(9, 9))).PassId;
        active.ShouldNotBe(old);

        (await MarkAsync(c, t, user, Verses(2, 2), passId: old)).PassId.ShouldBe(old);
        (await GetAsync(c, t, user))!.HebRefIds.ShouldBe(Verses(9, 9));
        (await GetAsync(c, t, user))!.PassName.ShouldBe("Durchgang 2");

        await c.ExecuteAsync("""UPDATE "unshackled-word"."ReadingPasses" SET "FinishedAt" = now() WHERE "Id" = @Id""", new { Id = old }, t);
        (await MarkAsync(c, t, user, Verses(3, 3), passId: old)).Status.ShouldBe(ReadingStatus.PassFinished);
        (await GetAsync(c, t, user, old))!.HebRefIds.ShouldBe(Verses(1, 2));
    });

    [Fact]
    public async Task ParallelFirstTicks_ShouldEndInOneReadThrough()
    {
        // Needs committed rows on two connections, so it cleans up after itself instead of rolling back.
        using var c1 = await OpenAsync();
        using var c2 = await OpenAsync();
        var user = await NewUserAsync(c1, null);
        try
        {
            using var t1 = c1.BeginTransaction();
            using var t2 = c2.BeginTransaction();
            var first = await MarkAsync(c1, t1, user, Verses(1, 1));
            var second = MarkAsync(c2, t2, user, Verses(2, 2));
            await Task.Delay(200, TestContext.Current.CancellationToken);
            second.IsCompleted.ShouldBeFalse("the second insert waits for the first transaction");
            t1.Commit();

            (await second).PassId.ShouldBe(first.PassId);
            t2.Commit();
            (await ReadingRepository.GetChapterAsync(c1, null, user, null, John3, John3 + 999))!.HebRefIds.ShouldBe(Verses(1, 2));
        }
        finally
        {
            await c1.ExecuteAsync("""
                DELETE FROM "unshackled-word"."ReadingPasses" WHERE "UserId" = @User;
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = @User;
                """, new { User = user });
        }
    }
}
