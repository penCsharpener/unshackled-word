using System.Data;
using System.Diagnostics;
using System.Text.Json;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.Models.Publications;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Infrastructure.Books;
using UnshackledWord.Infrastructure.Repositories;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0047.15 and 0047.16 against a real Postgres: export and import of the library. One rolled-back transaction per test, also for the admin
/// log; the test of the failing import uses the repository's own transaction. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("BookLibraryDatabase")]
public class LibraryTransferDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _mark = "x" + Guid.NewGuid().ToString("N")[..10];

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);

        return connection;
    }

    private static Task<int> NewUserAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction) => connection.QuerySingleAsync<int>("""
        INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
        VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
        RETURNING "Id"
        """, new { Name = "book-transfer-" + Guid.NewGuid().ToString("N") }, transaction);

    private static async Task WithTransactionAsync(Func<NpgsqlConnection, NpgsqlTransaction, int, Task> test)
    {
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(Ct);

        await test(connection, transaction, await NewUserAsync(connection, transaction));

        await transaction.RollbackAsync(Ct);
    }

    private static string NewIsbn()
    {
        // 979 and random digits, with the check digit
        var digits = "9798" + string.Concat(Enumerable.Range(0, 8).Select(_ => Random.Shared.Next(10)));
        var sum = digits.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        var isbn = digits + (10 - sum % 10) % 10;
        Isbn.TryNormalize(isbn, out _).ShouldBe(IsbnError.None);

        return isbn;
    }

    private FileBook Book(int position, string title, string[]? isbns = null, string author = "Owen", string? publisher = null, int lastPage = 100) =>
        new(position, $"{title} {_mark}", null, [new AuthorData($"{author} {_mark}", "John", null)],
            publisher is null ? null : new PublisherData($"{publisher} {_mark}", "Edinburgh"), 1, lastPage, null, null, null, isbns ?? []);

    private static Task<LibraryImportResult> ImportAsync(IDbConnection connection, IDbTransaction transaction, int userId, IReadOnlyList<FileBook> books,
        bool preview = false) =>
        LibraryRepository.ImportBooksAsync(connection, transaction, new AdminLogRepository(null!), userId, books, 0, preview, Ct);

    private static Task<(int Books, int Authors, int Publishers)> CountAsync(IDbConnection connection, IDbTransaction? transaction, int userId) =>
        connection.QuerySingleAsync<(int, int, int)>("""
            SELECT (SELECT count(*)::int4 FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @userId)
                 , (SELECT count(*)::int4 FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = @userId)
                 , (SELECT count(*)::int4 FROM "unshackled-word"."LibraryPublishers" WHERE "CreatedByUserId" = @userId)
            """, new { userId }, transaction);

    [Fact]
    public Task The_export_comes_in_completely_and_only_once() => WithTransactionAsync(async (c, t, user) =>
    {
        var isbns = new[] { NewIsbn(), NewIsbn() }.Order().ToArray();
        FileBook[] books =
        [
            new(1, $"Beta {_mark}", "Sub", [new AuthorData($"Zwei {_mark}", null, "note"), new AuthorData($"Eins {_mark}", "E", null)],
                new PublisherData($"Verlag {_mark}", "Wien"), 5, 300, 2019, "2.", "About", isbns),
            Book(2, "alpha"),
        ];
        await ImportAsync(c, t, user, books);

        var exported = (await LibraryRepository.ExportBooksAsync(c, t, Ct)).Where(b => b.Title!.Contains(_mark)).ToList();

        exported.Select(b => b.Title).ShouldBe([$"alpha {_mark}", $"Beta {_mark}"]);
        exported[1].Authors!.Select(a => a!.LastName).ShouldBe([$"Zwei {_mark}", $"Eins {_mark}"]);

        await c.ExecuteAsync("""DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @user""", new { user }, t);
        var read = new List<FileBook>();
        var reader = new LibraryFileBookReader(TimeProvider.System);
        foreach (var book in exported)
        {
            var element = JsonSerializer.SerializeToElement(book, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            reader.TryRead(element, read.Count + 1, out var parsed, out _, out var field).ShouldBeTrue(field);
            read.Add(parsed!);
        }

        (await ImportAsync(c, t, user, read)).AddedBooks.ShouldBe(2);
        (await LibraryRepository.ExportBooksAsync(c, t, Ct)).Where(b => b.Title!.Contains(_mark))
            .Select(b => JsonSerializer.Serialize(b)).ShouldBe(exported.Select(b => JsonSerializer.Serialize(b)));

        var again = await ImportAsync(c, t, user, read);
        (again.AddedBooks, again.AddedAuthors, again.AddedPublishers).ShouldBe((0, 0, 0));
        (await CountAsync(c, t, user)).ShouldBe((2, 3, 1));
    });

    [Fact]
    public Task Matching_authors_publishers_and_books() => WithTransactionAsync(async (c, t, user) =>
    {
        var known = NewIsbn();
        var unused = NewIsbn();
        await ImportAsync(c, t, user, [Book(1, "Holiness", [known]), Book(2, "Old  Paths", publisher: "Banner")]);

        var second = await NewUserAsync(c, t);
        var result = await ImportAsync(c, t, second,
        [
            Book(1, "Other title", [unused, known]),
            // case and repeated spaces do not count
            Book(2, "old paths", author: "OWEN"),
            Book(3, "Old  Paths", lastPage: 101, publisher: "BANNER"),
            Book(4, "Holiness", [NewIsbn()]),
            Book(5, "Twice"),
            Book(6, "twice"),
        ]);

        result.Books.Select(b => b.Match.Kind).ShouldBe(
        [
            LibraryMatchKind.IsbnExists, LibraryMatchKind.SameBook, LibraryMatchKind.New, LibraryMatchKind.New, LibraryMatchKind.New,
            LibraryMatchKind.TwiceInFile,
        ]);
        result.Books[0].Match.BookId.ShouldNotBeNull();
        // authors and publisher of the first import are used, not changed
        (result.AddedBooks, result.AddedAuthors, result.AddedPublishers).ShouldBe((3, 0, 0));
        (await LibraryRepository.GetBookByIsbnAsync(c, t, unused, Ct)).ShouldBeNull();
        (await CountAsync(c, t, second)).ShouldBe((3, 0, 0));
    });

    [Fact]
    public Task The_preview_writes_nothing_and_the_import_is_logged() => WithTransactionAsync(async (c, t, user) =>
    {
        FileBook[] books = [Book(1, "One", publisher: "P"), Book(2, "Two", author: "Ryle"), Book(3, "Three")];

        var preview = await ImportAsync(c, t, user, books, preview: true);

        (preview.AddedBooks, preview.AddedAuthors, preview.AddedPublishers).ShouldBe((3, 2, 1));
        (await CountAsync(c, t, user)).ShouldBe((0, 0, 0));
        (await c.ExecuteScalarAsync<int>("""SELECT count(*)::int4 FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @user""", new { user }, t))
            .ShouldBe(0);

        var result = await ImportAsync(c, t, user, books);

        (result.AddedBooks, result.AddedAuthors, result.AddedPublishers).ShouldBe((3, 2, 1));
        var (action, details) = await c.QuerySingleAsync<(string, string)>(
            """SELECT "Action", "Details"::text FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @user""", new { user }, t);
        action.ShouldBe(AdminLogActions.LibraryImported);
        using var json = JsonDocument.Parse(details);
        json.RootElement.GetProperty("books").GetInt32().ShouldBe(3);
        json.RootElement.GetProperty("bookIds").GetArrayLength().ShouldBe(3);
        json.RootElement.GetProperty("authorIds").GetArrayLength().ShouldBe(2);
        json.RootElement.GetProperty("publisherIds").GetArrayLength().ShouldBe(1);
    });

    [Fact]
    public Task The_largest_library_file_takes_less_than_a_minute() => WithTransactionAsync(async (c, t, user) =>
    {
        var books = Enumerable.Range(1, LibraryTransferService.MaxBooks)
            .Select(i => Book(i, $"Band {i}", i % 2 == 0 ? [NewIsbn()] : null, $"Autor {i % 700}", $"Verlag {i % 50}"))
            .ToList();

        var watch = Stopwatch.StartNew();
        var preview = await ImportAsync(c, t, user, books, preview: true);
        var previewTime = watch.Elapsed;
        var result = await ImportAsync(c, t, user, books);
        var importTime = watch.Elapsed - previewTime;
        var again = await ImportAsync(c, t, user, books);
        var againTime = watch.Elapsed - previewTime - importTime;

        TestContext.Current.TestOutputHelper!.WriteLine($"preview {previewTime}, import {importTime}, second import {againTime}");

        // the ISBNs are random, so that one may repeat
        preview.AddedBooks.ShouldBeGreaterThan(LibraryTransferService.MaxBooks - 20);
        result.AddedBooks.ShouldBe(preview.AddedBooks);
        again.AddedBooks.ShouldBe(0);
        importTime.ShouldBeLessThan(TimeSpan.FromSeconds(60));
    });

    [Fact]
    public async Task An_error_in_the_middle_leaves_nothing_behind()
    {
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateDbConnectionAsync(Arg.Any<CancellationToken>()).Returns(async _ => (IDbConnection)await OpenAsync());
        // the log is the last write, after books, authors and publishers
        var log = Substitute.For<IAdminLogRepository>();
        log.AppendAsync(default!, default!, default).ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("boom")));

        await using var connection = await OpenAsync();
        var user = await NewUserAsync(connection, null);
        try
        {
            var repository = new LibraryRepository(factory, log);

            await Should.ThrowAsync<InvalidOperationException>(() => repository.ImportAsync(user, [Book(1, "One", publisher: "P")], 0, false, Ct));

            (await CountAsync(connection, null, user)).ShouldBe((0, 0, 0));
            (await repository.ImportAsync(user, [Book(1, "One", publisher: "P")], 0, true, Ct)).AddedBooks.ShouldBe(1);
            (await CountAsync(connection, null, user)).ShouldBe((0, 0, 0));
        }
        finally
        {
            await connection.ExecuteAsync("""
                DELETE FROM "unshackled-word"."LibraryBooks" WHERE "CreatedByUserId" = @user;
                DELETE FROM "unshackled-word"."LibraryAuthors" WHERE "CreatedByUserId" = @user;
                DELETE FROM "unshackled-word"."LibraryPublishers" WHERE "CreatedByUserId" = @user;
                DELETE FROM "unshackled-word"."Users" WHERE "Id" = @user;
                """, new { user });
        }
    }
}
