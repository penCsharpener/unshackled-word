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
    public async Task MarkRange_ShouldMarkEveryExistingVerseOfTheRange_AndRefuseAnEmptyOne() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var verses = Verses(1, 5);

        var marked = await ReadingRepository.MarkRangeAsync(c, t, user, null, verses[0], verses[^1], true, Prefix);
        var empty = await ReadingRepository.MarkRangeAsync(c, t, user, null, 99000000, 99999999, true, Prefix);

        marked.ChangedHebRefIds.Order().ShouldBe(verses);
        empty.Status.ShouldBe(ReadingStatus.UnknownVerse);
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

    private static Task<ReadingPass> CreateAsync(IDbConnection c, IDbTransaction t, int userId, string name) => ReadingRepository.CreatePassAsync(c, t, userId, name);

    private static Task<ReadingPass?> UpdateAsync(IDbConnection c, IDbTransaction t, int userId, int passId, bool? active = null, bool? finished = null, string? name = null) =>
        ReadingRepository.UpdatePassAsync(c, t, userId, passId, new ReadingPassChange(name, active, finished));

    private static async Task<ReadingPass> FindAsync(IDbConnection c, IDbTransaction t, int userId, int passId) =>
        (await ReadingRepository.ListPassesAsync(c, t, userId)).Single(p => p.Id == passId);

    [Fact]
    public async Task Overview_ShouldCountElb1871Verses() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var pass = (await CreateAsync(c, t, user, "Test")).Id;
        await MarkAsync(c, t, user, Verses(1, 5), passId: pass);

        var overview = (await ReadingRepository.GetOverviewAsync(c, t, user, pass))!;

        overview.Chapters.Single(x => x is { BookId: 1, Chapter: 31 }).Total.ShouldBe(54);
        overview.Chapters.Count(x => x.BookId == 39).ShouldBe(3);
        overview.Chapters.Sum(x => x.Total).ShouldBe(31169);
        overview.Pass.TotalVerses.ShouldBe(31169);
        overview.Chapters.Single(x => x is { BookId: 43, Chapter: 3 }).Read.ShouldBe(5);
        overview.Chapters.Sum(x => x.Read).ShouldBe(5);
        overview.Pass.ReadVerses.ShouldBe(5);
        overview.LastHebRefId.ShouldBe(43_003_005);
        overview.Chapters.Where(x => x.FirstVerse != 1).ShouldBe([new ReadingChapterCount(19, 143, 0, 12, 2)]);
    });

    [Fact]
    public async Task SecondReadThrough_ShouldStartEmptyAndActive_AndTheFirstKeepsItsVerses() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var first = (await MarkAsync(c, t, user, Verses(1, 5))).PassId!.Value;

        var second = await CreateAsync(c, t, user, "2027");

        second.IsActive.ShouldBeTrue();
        second.ReadVerses.ShouldBe(0);
        (await FindAsync(c, t, user, first)).IsActive.ShouldBeFalse();
        (await FindAsync(c, t, user, first)).ReadVerses.ShouldBe(5);
        (await GetAsync(c, t, user))!.PassName.ShouldBe("2027");
        (await GetAsync(c, t, user))!.HebRefIds.ShouldBeEmpty();
        (await GetAsync(c, t, user, first))!.HebRefIds.Count.ShouldBe(5);
        (await ReadingRepository.ListPassesAsync(c, t, user)).Count(p => p.IsActive).ShouldBe(1);
    });

    [Fact]
    public async Task Finish_ShouldDeactivate_Activate_ShouldReopen_AndAFinishedOneRefusesTicks() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var first = (await MarkAsync(c, t, user, Verses(1, 2))).PassId!.Value;

        var finished = (await UpdateAsync(c, t, user, first, finished: true))!;
        finished.IsActive.ShouldBeFalse();
        finished.FinishedAt.ShouldNotBeNull();
        (await MarkAsync(c, t, user, Verses(3, 3), passId: first)).Status.ShouldBe(ReadingStatus.PassFinished);

        var reopened = (await UpdateAsync(c, t, user, first, active: true))!;
        reopened.IsActive.ShouldBeTrue();
        reopened.FinishedAt.ShouldBeNull();
        (await MarkAsync(c, t, user, Verses(3, 3), passId: first)).Status.ShouldBe(ReadingStatus.Ok);

        var second = await CreateAsync(c, t, user, "2027");
        (await UpdateAsync(c, t, user, first, finished: true))!.IsActive.ShouldBeFalse();
        (await UpdateAsync(c, t, user, first, finished: false))!.IsActive.ShouldBeFalse();
        (await FindAsync(c, t, user, first)).FinishedAt.ShouldBeNull();
        (await FindAsync(c, t, user, second.Id)).IsActive.ShouldBeTrue();

        (await UpdateAsync(c, t, user, first, active: true))!.IsActive.ShouldBeTrue();
        (await FindAsync(c, t, user, second.Id)).IsActive.ShouldBeFalse();
        (await UpdateAsync(c, t, user, first, name: "Neu"))!.Name.ShouldBe("Neu");
    });

    [Fact]
    public async Task ReadThroughOfAnotherUser_ShouldBeInvisibleForOverviewUpdateAndDelete() => await WithTransactionAsync(async (c, t) =>
    {
        var owner = await NewUserAsync(c, t);
        var stranger = await NewUserAsync(c, t);
        var pass = (await MarkAsync(c, t, owner, Verses(1, 5))).PassId!.Value;

        (await ReadingRepository.GetOverviewAsync(c, t, stranger, pass)).ShouldBeNull();
        (await UpdateAsync(c, t, stranger, pass, finished: true)).ShouldBeNull();
        (await ReadingRepository.DeletePassAsync(c, t, stranger, pass)).ShouldBeFalse();
        (await ReadingRepository.ListPassesAsync(c, t, stranger)).ShouldBeEmpty();
        (await FindAsync(c, t, owner, pass)).IsActive.ShouldBeTrue();
        (await GetAsync(c, t, owner))!.HebRefIds.Count.ShouldBe(5);
    });

    [Fact]
    public async Task Delete_ShouldRemoveTheTicks() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var pass = (await MarkAsync(c, t, user, Verses(1, 5))).PassId!.Value;

        (await ReadingRepository.DeletePassAsync(c, t, user, pass)).ShouldBeTrue();

        (await ReadingRepository.DeletePassAsync(c, t, user, pass)).ShouldBeFalse();
        (await c.ExecuteScalarAsync<int>("""SELECT count(*)::int4 FROM "unshackled-word"."ReadingPassVerses" WHERE "PassId" = @Id""", new { Id = pass }, t)).ShouldBe(0);
        (await GetAsync(c, t, user))!.PassId.ShouldBeNull();
    });

    [Fact]
    public async Task ParallelActivation_ShouldLeaveExactlyOneActiveReadThrough()
    {
        using var setup = await OpenAsync();
        var user = await NewUserAsync(setup, null);
        try
        {
            var ids = new List<int>();
            for (var i = 0; i < 4; i++)
            {
                ids.Add((await CreateInTransactionAsync(setup, user, "P" + i)).Id);
            }

            await Task.WhenAll(Enumerable.Range(0, 12).Select(async i =>
            {
                using var connection = await OpenAsync();
                using var transaction = connection.BeginTransaction();
                if (i % 3 == 0)
                {
                    await CreateAsync(connection, transaction, user, "N" + i);
                }
                else if (i % 3 == 1)
                {
                    await UpdateAsync(connection, transaction, user, ids[i % ids.Count], active: true);
                }
                else
                {
                    await MarkAsync(connection, transaction, user, Verses(i, i));
                }

                transaction.Commit();
            }));

            var passes = await ReadingRepository.ListPassesAsync(setup, null, user);
            passes.Count(p => p.IsActive).ShouldBe(1);
        }
        finally
        {
            await setup.ExecuteAsync("""
                DELETE FROM "unshackled-word"."ReadingPasses" WHERE "UserId" = @User;
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = @User;
                """, new { User = user });
        }
    }

    private static async Task<ReadingPass> CreateInTransactionAsync(IDbConnection c, int userId, string name)
    {
        using var transaction = c.BeginTransaction();
        var pass = await CreateAsync(c, transaction, userId, name);
        transaction.Commit();

        return pass;
    }
}

