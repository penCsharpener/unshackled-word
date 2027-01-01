using Dapper;
using Npgsql;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0047.1 against a real Postgres (migration 0092): the keys, checks and foreign keys of the library and reading tables. One rolled-back
/// transaction per test, fresh users. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class BookLibraryDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Isbn1 = "9783161484100";
    private const string Isbn2 = "9780306406157";

    private sealed record Ctx(NpgsqlConnection C, NpgsqlTransaction T, int User, int OtherUser)
    {
        private static CancellationToken Ct => TestContext.Current.CancellationToken;

        public Task ExecuteAsync(string sql, object? args = null) => C.ExecuteAsync(new CommandDefinition(sql, args, T, cancellationToken: Ct));

        public Task<int> ScalarAsync(string sql, object? args = null) =>
            C.ExecuteScalarAsync<int>(new CommandDefinition(sql, args, T, cancellationToken: Ct));

        /// <summary>The refused statement is undone by a savepoint, so the test can go on in the same transaction.</summary>
        public async Task ShouldRefuseAsync(string sqlState, string constraint, Func<Task> write)
        {
            await T.SaveAsync("refused", Ct);
            var error = await Should.ThrowAsync<PostgresException>(write);
            await T.RollbackAsync("refused", Ct);

            error.SqlState.ShouldBe(sqlState);
            error.ConstraintName.ShouldBe(constraint);
        }

        public Task<int> AddAuthorAsync(string lastName, string? firstName = null, string? note = null) => ScalarAsync("""
            INSERT INTO "unshackled-word"."LibraryAuthors" ("LastName", "FirstName", "Note", "CreatedByUserId")
            VALUES (@lastName, @firstName, @note, @User)
            RETURNING "Id"
            """, new { lastName, firstName, note, User });

        public Task<int> AddPublisherAsync(string name) => ScalarAsync("""
            INSERT INTO "unshackled-word"."LibraryPublishers" ("Name", "CreatedByUserId")
            VALUES (@name, @User)
            RETURNING "Id"
            """, new { name, User });

        public Task<int> AddBookAsync(int? publisherId = null, int firstPage = 1, int lastPage = 300) => ScalarAsync("""
            INSERT INTO "unshackled-word"."LibraryBooks" ("Title", "PublisherId", "FirstPage", "LastPage", "CreatedByUserId")
            VALUES ('Testbuch', @publisherId, @firstPage, @lastPage, @User)
            RETURNING "Id"
            """, new { publisherId, firstPage, lastPage, User });

        public Task AddBookAuthorAsync(int bookId, int authorId) => ExecuteAsync("""
            INSERT INTO "unshackled-word"."LibraryBookAuthors" ("BookId", "AuthorId", "Position")
            VALUES (@bookId, @authorId, 1)
            """, new { bookId, authorId });

        public Task AddIsbnAsync(int bookId, string isbn) => ExecuteAsync("""
            INSERT INTO "unshackled-word"."LibraryBookIsbns" ("Isbn13", "BookId")
            VALUES (@isbn, @bookId)
            """, new { bookId, isbn });

        public Task<int> AddReadingAsync(int userId, int bookId, string state) => ScalarAsync("""
            INSERT INTO "unshackled-word"."BookReadings" ("UserId", "BookId", "FromPage", "ToPage", "State")
            VALUES (@userId, @bookId, 1, 300, @state)
            RETURNING "Id"
            """, new { userId, bookId, state });

        public Task DeleteAsync(string table, int id) => ExecuteAsync($"""DELETE FROM "unshackled-word"."{table}" WHERE "Id" = @id""", new { id });

        public Task<int> CountAsync(string table, string column, int id) =>
            ScalarAsync($"""SELECT count(*) FROM "unshackled-word"."{table}" WHERE "{column}" = @id""", new { id });
    }

    private static string Unique(string name) => $"{name} {Guid.NewGuid():N}";

    private static async Task WithTransactionAsync(Func<Ctx, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);

        async Task<int> NewUserAsync() => await connection.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = "library-" + Guid.NewGuid().ToString("N") }, transaction);

        // The ISBNs of the tests may exist in a filled database.
        await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."LibraryBookIsbns" WHERE "Isbn13" = ANY(@Isbns)""",
            new { Isbns = new[] { Isbn1, Isbn2 } }, transaction);

        await test(new Ctx(connection, transaction, await NewUserAsync(), await NewUserAsync()));

        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public Task IsbnOfAnotherBook_ShouldBeRefused() => WithTransactionAsync(async x =>
    {
        var first = await x.AddBookAsync();
        var second = await x.AddBookAsync();
        await x.AddIsbnAsync(first, Isbn1);

        await x.ShouldRefuseAsync(PostgresErrorCodes.UniqueViolation, "LibraryBookIsbns_PK", () => x.AddIsbnAsync(second, Isbn1));

        await x.AddIsbnAsync(second, Isbn2);
        (await x.CountAsync("LibraryBookIsbns", "BookId", second)).ShouldBe(1);
    });

    [Fact]
    public Task IsbnWithoutThirteenDigits_ShouldBeRefused() => WithTransactionAsync(async x =>
    {
        var book = await x.AddBookAsync();

        await x.ShouldRefuseAsync(PostgresErrorCodes.CheckViolation, "LibraryBookIsbns_Isbn13_CK", () => x.AddIsbnAsync(book, "0306406152"));
    });

    [Theory]
    [InlineData("finished")]
    [InlineData("abandoned")]
    public Task SecondOpenReading_ShouldBeRefused_ButNotBesideAClosedOne(string closed) => WithTransactionAsync(async x =>
    {
        var book = await x.AddBookAsync();
        await x.AddReadingAsync(x.User, book, closed);
        await x.AddReadingAsync(x.User, book, "open");

        await x.ShouldRefuseAsync(PostgresErrorCodes.UniqueViolation, "BookReadings_Open_UQ", () => x.AddReadingAsync(x.User, book, "open"));

        await x.AddReadingAsync(x.User, book, closed);
        await x.AddReadingAsync(x.OtherUser, book, "open");
        (await x.CountAsync("BookReadings", "BookId", book)).ShouldBe(4);
    });

    [Fact]
    public Task DeletingAUsedAuthorPublisherOrBook_ShouldBeRefused() => WithTransactionAsync(async x =>
    {
        var author = await x.AddAuthorAsync(Unique("Newton"));
        var publisher = await x.AddPublisherAsync(Unique("Verlag"));
        var book = await x.AddBookAsync(publisher);
        await x.AddBookAuthorAsync(book, author);
        await x.AddIsbnAsync(book, Isbn1);
        var reading = await x.AddReadingAsync(x.User, book, "finished");

        await x.ShouldRefuseAsync(PostgresErrorCodes.ForeignKeyViolation, "LibraryBookAuthors_LibraryAuthors_FK", () => x.DeleteAsync("LibraryAuthors", author));
        await x.ShouldRefuseAsync(PostgresErrorCodes.ForeignKeyViolation, "LibraryBooks_LibraryPublishers_FK", () => x.DeleteAsync("LibraryPublishers", publisher));
        await x.ShouldRefuseAsync(PostgresErrorCodes.ForeignKeyViolation, "BookReadings_LibraryBooks_FK", () => x.DeleteAsync("LibraryBooks", book));

        // unused again: the book takes its authors and ISBNs along, then author and publisher are free
        await x.DeleteAsync("BookReadings", reading);
        await x.DeleteAsync("LibraryBooks", book);
        (await x.CountAsync("LibraryBookAuthors", "BookId", book)).ShouldBe(0);
        (await x.CountAsync("LibraryBookIsbns", "BookId", book)).ShouldBe(0);
        await x.DeleteAsync("LibraryAuthors", author);
        await x.DeleteAsync("LibraryPublishers", publisher);
    });

    [Fact]
    public Task SameAuthorOrPublisherInOtherCase_ShouldBeRefused() => WithTransactionAsync(async x =>
    {
        var author = Unique("Newton");
        var publisher = Unique("Verlag");
        await x.AddAuthorAsync(author);
        await x.AddPublisherAsync(publisher);

        // no first name and no note count as empty text, not as "always different"
        await x.ShouldRefuseAsync(PostgresErrorCodes.UniqueViolation, "LibraryAuthors_Name_UQ", () => x.AddAuthorAsync(author.ToUpperInvariant()));
        await x.ShouldRefuseAsync(PostgresErrorCodes.UniqueViolation, "LibraryPublishers_Name_UQ", () => x.AddPublisherAsync(publisher.ToUpperInvariant()));

        await x.AddAuthorAsync(author, "John");
        await x.AddAuthorAsync(author, "John", "1725–1807");
    });

    [Theory]
    [InlineData(0, 300)]
    [InlineData(20, 19)]
    [InlineData(1, 10001)]
    public Task PagesOutsideTheRange_ShouldBeRefused(int firstPage, int lastPage) => WithTransactionAsync(async x =>
    {
        await x.ShouldRefuseAsync(PostgresErrorCodes.CheckViolation, "LibraryBooks_Pages_CK", () => x.AddBookAsync(null, firstPage, lastPage));
    });

    [Fact]
    public Task DeletingAReading_ShouldTakeItsEntriesAndGoalLinks_ButKeepTheGoal() => WithTransactionAsync(async x =>
    {
        var reading = await x.AddReadingAsync(x.User, await x.AddBookAsync(), "open");
        var goal = await x.ScalarAsync("""
            INSERT INTO "unshackled-word"."StudyGoals" ("UserId", "Name", "DueDate")
            VALUES (@User, 'Prüfung', DATE '2027-06-30')
            RETURNING "Id"
            """, new { x.User });
        await x.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StudyGoalReadings" ("GoalId", "ReadingId")
            VALUES (@goal, @reading);

            INSERT INTO "unshackled-word"."BookReadingEntries" ("ReadingId", "ReadOn", "FromPage", "ToPage")
            VALUES (@reading, NULL, 1, 20),
                   (@reading, DATE '2027-01-01', 11, 30);
            """, new { goal, reading });
        (await x.CountAsync("BookReadingEntries", "ReadingId", reading)).ShouldBe(2);

        await x.DeleteAsync("BookReadings", reading);

        (await x.CountAsync("BookReadingEntries", "ReadingId", reading)).ShouldBe(0);
        (await x.CountAsync("StudyGoalReadings", "GoalId", goal)).ShouldBe(0);
        (await x.CountAsync("StudyGoals", "Id", goal)).ShouldBe(1);
    });
}
