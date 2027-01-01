using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Infrastructure.Books;

/// <summary>
/// Export and import of the library (roadmap 0047.15 and 0047.16). <see cref="PlanBooksAsync(IDbConnection, IDbTransaction, IReadOnlyList{FileBook}, CancellationToken)"/>
/// and <see cref="AddBooksAsync"/> work on a given transaction, so that the import of a user's own data can use them as well. All statements are
/// set-based: their number does not depend on the number of books.
/// </summary>
public sealed partial class LibraryRepository : ILibraryTransferRepository
{
    public async Task<IReadOnlyList<LibraryFileBook>> ExportBooksAsync(CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ExportBooksAsync(connection, null, token);
    }

    public static async Task<IReadOnlyList<LibraryFileBook>> ExportBooksAsync(IDbConnection connection, IDbTransaction? transaction,
        CancellationToken token = default)
    {
        const string sql = $"""
                            {SelectBook}
                            ORDER BY lower(b."Title"), b."Id"
                            """;

        var rows = (await connection.QueryAsync<BookRow>(new CommandDefinition(sql, transaction: transaction, cancellationToken: token))).AsList();

        return (await WithAuthorsAsync(connection, transaction, rows, token)).Select(ToFileBook).ToList();
    }

    /// <summary>The given books as a file holds them, with their id, by title and id.</summary>
    public static async Task<IReadOnlyList<(int Id, LibraryFileBook Book)>> ExportBooksByIdAsync(IDbConnection connection,
        IDbTransaction transaction, int[] ids, CancellationToken token = default)
    {
        const string sql = $"""
                            {SelectBook}
                            WHERE 1=1
                                AND b."Id" = ANY(@Ids)
                            ORDER BY lower(b."Title"), b."Id"
                            """;

        var rows = (await connection.QueryAsync<BookRow>(new CommandDefinition(sql, new { Ids = ids }, transaction, cancellationToken: token)))
            .AsList();

        return (await WithAuthorsAsync(connection, transaction, rows, token)).Select(b => (b.Id, ToFileBook(b))).ToList();
    }

    private static LibraryFileBook ToFileBook(LibraryBook b) => new()
    {
        Title = b.Data.Title,
        Subtitle = b.Data.Subtitle,
        Authors = b.Authors.Select(a => new LibraryFileAuthor(a.LastName, a.FirstName, a.Note)).ToList(),
        Publisher = b.Publisher is { } p ? new LibraryFilePublisher(p.Name, p.Place) : null,
        FirstPage = b.Data.FirstPage,
        LastPage = b.Data.LastPage,
        Year = b.Data.Year,
        Edition = b.Data.Edition,
        Description = b.Data.Description,
        Isbns = b.Data.Isbns,
    };

    public async Task<LibraryImportResult> ImportAsync(int adminUserId, IReadOnlyList<FileBook> books, int dropped, bool preview,
        CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await ImportBooksAsync(connection, transaction, _adminLog, adminUserId, books, dropped, preview, token);

        // without a commit the transaction is rolled back
        if (!preview) transaction.Commit();

        return result;
    }

    /// <param name="dropped">How many books of the file were refused before, for the admin log.</param>
    public static async Task<LibraryImportResult> ImportBooksAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int adminUserId, IReadOnlyList<FileBook> books, int dropped, bool preview, CancellationToken token = default)
    {
        // as for a merge: readers go on, writers of books wait, and the decisions are taken under the lock
        if (!preview) await LockBooksTableAsync(connection, transaction, "EXCLUSIVE", token);

        var plan = await PlanBooksAsync(connection, transaction, books, token);
        if (preview) return new LibraryImportResult(plan.Books, plan.NewBooks.Count, plan.NewAuthors, plan.NewPublishers);

        var added = await AddBooksAsync(connection, transaction, plan, adminUserId, token);

        var details = JsonSerializer.Serialize(new
        {
            books = added.BookIds.Count,
            authors = added.AuthorIds.Count,
            publishers = added.PublisherIds.Count,
            dropped = dropped + books.Count - added.BookIds.Count,
            bookIds = added.BookIds,
            authorIds = added.AuthorIds,
            publisherIds = added.PublisherIds,
        }, Json);
        await adminLog.AppendAsync(new AdminLogEntry(adminUserId, AdminLogActions.LibraryImported, DetailsJson: details), transaction, token);

        return new LibraryImportResult(plan.Books, added.BookIds.Count, added.AuthorIds.Count, added.PublisherIds.Count);
    }

    /// <summary>
    /// Decides for every book and reads which authors and publishers are missing; writes nothing. Existing authors and publishers are locked against
    /// deletion until the transaction ends.
    /// </summary>
    public static async Task<LibraryBooksPlan> PlanBooksAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyList<FileBook> books,
        CancellationToken token = default)
    {
        var folded = await FoldAsync(connection, transaction, books, token);
        var isbns = await ExistingIsbnsAsync(connection, transaction, books, token);
        var same = await ExistingKeysAsync(connection, transaction, books, folded, token);

        var matcher = new LibraryMatcher(isbns, same);
        var matches = books.Select(b => new FileBookMatch(b, matcher.Match(b.Position, b.Isbns, LibraryMatcher.Key(folded.Loose[b.Title],
            b.Authors.Select(a => (folded.Loose[a.LastName], folded.Loose[a.FirstName ?? string.Empty])), b.LastPage - b.FirstPage + 1)))).ToList();

        var added = matches.Where(m => m.Match.Kind == LibraryMatchKind.New).Select(m => m.Book).ToList();

        return new LibraryBooksPlan(matches, added, folded,
            await ExistingAuthorsAsync(connection, transaction, Needed.Authors(added, folded), token),
            await ExistingPublishersAsync(connection, transaction, Needed.Publishers(added, folded), token));
    }

    /// <summary>
    /// Adds the new books of a plan with their missing authors and publishers, <paramref name="userId"/> as creator. The caller holds the lock of the
    /// table <c>LibraryBooks</c> since before the plan.
    /// </summary>
    public static async Task<LibraryBooksAdded> AddBooksAsync(IDbConnection connection, IDbTransaction transaction, LibraryBooksPlan plan, int userId,
        CancellationToken token = default)
    {
        const string nextIds = """
                               SELECT nextval(pg_get_serial_sequence('"unshackled-word"."LibraryBooks"', 'Id'))::int4
                               FROM generate_series(1, @Count)
                               """;

        const string insertBooks = """
                                   INSERT INTO "unshackled-word"."LibraryBooks"
                                       ("Id", "Title", "Subtitle", "PublisherId", "FirstPage", "LastPage", "Year", "Edition", "Description", "CreatedByUserId")
                                   OVERRIDING SYSTEM VALUE
                                   SELECT u."Id", u."Title", u."Subtitle", u."PublisherId", u."FirstPage", u."LastPage", u."Year"::int2, u."Edition"
                                        , u."Description", @UserId
                                   FROM unnest(@Ids, @Titles, @Subtitles, @PublisherIds, @FirstPages, @LastPages, @Years, @Editions, @Descriptions)
                                       AS u("Id", "Title", "Subtitle", "PublisherId", "FirstPage", "LastPage", "Year", "Edition", "Description")
                                   """;

        const string insertBookAuthors = """
                                         INSERT INTO "unshackled-word"."LibraryBookAuthors" ("BookId", "AuthorId", "Position")
                                         SELECT u."BookId", u."AuthorId", u."Position"::int2
                                         FROM unnest(@BookIds, @AuthorIds, @Positions) AS u("BookId", "AuthorId", "Position")
                                         """;

        const string insertIsbns = """
                                   INSERT INTO "unshackled-word"."LibraryBookIsbns" ("Isbn13", "BookId")
                                   SELECT u."Isbn13", u."BookId"
                                   FROM unnest(@Isbns, @BookIds) AS u("Isbn13", "BookId")
                                   ORDER BY u."Isbn13"
                                   """;

        var books = plan.NewBooks;
        if (books.Count == 0) return new LibraryBooksAdded(new Dictionary<int, int>(), [], [], []);

        var (authorIds, newAuthorIds) = await AddAuthorsAsync(connection, transaction, plan, userId, token);
        var (publisherIds, newPublisherIds) = await AddPublishersAsync(connection, transaction, plan, userId, token);

        var ids = (await connection.QueryAsync<int>(new CommandDefinition(nextIds, new { books.Count }, transaction, cancellationToken: token)))
            .Order().ToArray();

        await connection.ExecuteAsync(new CommandDefinition(insertBooks, new
        {
            Ids = ids,
            Titles = books.Select(b => b.Title).ToArray(),
            Subtitles = books.Select(b => b.Subtitle).ToArray(),
            PublisherIds = books.Select(b => b.Publisher is { } p ? publisherIds[plan.Folded.Strict[p.Name]] : (int?)null).ToArray(),
            FirstPages = books.Select(b => b.FirstPage).ToArray(),
            LastPages = books.Select(b => b.LastPage).ToArray(),
            Years = books.Select(b => b.Year).ToArray(),
            Editions = books.Select(b => b.Edition).ToArray(),
            Descriptions = books.Select(b => b.Description).ToArray(),
            UserId = userId,
        }, transaction, cancellationToken: token));

        // Distinct: two names may be one author for Postgres only
        var links = books.SelectMany((b, i) => b.Authors.Select(a => authorIds[plan.Folded.AuthorKey(a)]).Distinct()
            .Select((authorId, position) => (BookId: ids[i], AuthorId: authorId, Position: position + 1))).ToList();
        await connection.ExecuteAsync(new CommandDefinition(insertBookAuthors, new
        {
            BookIds = links.Select(l => l.BookId).ToArray(),
            AuthorIds = links.Select(l => l.AuthorId).ToArray(),
            Positions = links.Select(l => l.Position).ToArray(),
        }, transaction, cancellationToken: token));

        var isbns = books.SelectMany((b, i) => b.Isbns.Select(isbn => (Isbn: isbn, BookId: ids[i]))).ToList();
        if (isbns.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(insertIsbns, new
            {
                Isbns = isbns.Select(i => i.Isbn).ToArray(),
                BookIds = isbns.Select(i => i.BookId).ToArray(),
            }, transaction, cancellationToken: token));
        }

        return new LibraryBooksAdded(books.Select((b, i) => (b.Position, Id: ids[i])).ToDictionary(x => x.Position, x => x.Id), ids, newAuthorIds,
            newPublisherIds);
    }

    /// <summary>Lower case as Postgres does it, for every name of the file in one statement.</summary>
    private static async Task<FoldedTexts> FoldAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyList<FileBook> books,
        CancellationToken token)
    {
        const string sql = """
                           SELECT u."Text"
                                , lower(u."Text") AS "Strict"
                                , lower(btrim(regexp_replace(u."Text", '\s+', ' ', 'g'))) AS "Loose"
                           FROM unnest(@Texts) AS u("Text")
                           """;

        var texts = books.SelectMany(b => b.Authors.SelectMany(a => new[] { a.LastName, a.FirstName ?? string.Empty, a.Note ?? string.Empty })
                .Append(b.Title)
                .Append(b.Publisher?.Name ?? string.Empty))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var rows = (await connection.QueryAsync<FoldedRow>(new CommandDefinition(sql, new { Texts = texts }, transaction, cancellationToken: token)))
            .AsList();

        return new FoldedTexts(rows.ToDictionary(r => r.Text, r => r.Strict, StringComparer.Ordinal),
            rows.ToDictionary(r => r.Text, r => r.Loose, StringComparer.Ordinal));
    }

    private static async Task<Dictionary<string, int>> ExistingIsbnsAsync(IDbConnection connection, IDbTransaction transaction,
        IReadOnlyList<FileBook> books, CancellationToken token)
    {
        const string sql = """
                           SELECT i."Isbn13"::text AS "Isbn13"
                                , i."BookId"
                           FROM "unshackled-word"."LibraryBookIsbns" i
                           WHERE 1=1
                               AND i."Isbn13" = ANY(@Isbns)
                           """;

        var rows = await connection.QueryAsync<(string Isbn13, int BookId)>(new CommandDefinition(sql,
            new { Isbns = books.SelectMany(b => b.Isbns).Distinct().ToArray() }, transaction, cancellationToken: token));

        return rows.ToDictionary(r => r.Isbn13, r => r.BookId, StringComparer.Ordinal);
    }

    /// <summary>The keys of the stored books with the title of an imported book without ISBN.</summary>
    private static async Task<Dictionary<string, int>> ExistingKeysAsync(IDbConnection connection, IDbTransaction transaction,
        IReadOnlyList<FileBook> books, FoldedTexts folded, CancellationToken token)
    {
        const string sql = """
                           SELECT b."Id" AS "BookId"
                                , t."Title"
                                , b."LastPage" - b."FirstPage" + 1 AS "Pages"
                                , coalesce(lower(btrim(regexp_replace(a."LastName", '\s+', ' ', 'g'))), '') AS "LastName"
                                , coalesce(lower(btrim(regexp_replace(a."FirstName", '\s+', ' ', 'g'))), '') AS "FirstName"
                           FROM "unshackled-word"."LibraryBooks" b
                               CROSS JOIN LATERAL (SELECT lower(btrim(regexp_replace(b."Title", '\s+', ' ', 'g'))) AS "Title") t
                               LEFT JOIN "unshackled-word"."LibraryBookAuthors" ba ON ba."BookId" = b."Id"
                               LEFT JOIN "unshackled-word"."LibraryAuthors" a ON a."Id" = ba."AuthorId"
                           WHERE 1=1
                               AND t."Title" = ANY(@Titles)
                           ORDER BY b."Id"
                           """;

        var titles = books.Where(b => b.Isbns.Count == 0).Select(b => folded.Loose[b.Title]).Distinct().ToArray();
        var keys = new Dictionary<string, int>(StringComparer.Ordinal);
        if (titles.Length == 0) return keys;

        var rows = await connection.QueryAsync<SameBookRow>(new CommandDefinition(sql, new { Titles = titles }, transaction,
            cancellationToken: token));
        foreach (var book in rows.GroupBy(r => r.BookId))
        {
            var first = book.First();
            keys.TryAdd(LibraryMatcher.Key(first.Title, book.Select(r => (r.LastName, r.FirstName)), first.Pages), book.Key);
        }

        return keys;
    }

    private static async Task<Dictionary<(string, string, string), int>> ExistingAuthorsAsync(IDbConnection connection, IDbTransaction transaction,
        IReadOnlyDictionary<(string, string, string), AuthorData> authors, CancellationToken token)
    {
        const string sql = """
                           SELECT a."Id"
                                , lower(a."LastName") AS "LastName"
                                , lower(coalesce(a."FirstName", '')) AS "FirstName"
                                , lower(coalesce(a."Note", '')) AS "Note"
                           FROM "unshackled-word"."LibraryAuthors" a
                           WHERE 1=1
                               AND lower(a."LastName") = ANY(@LastNames)
                           ORDER BY a."Id"
                           FOR KEY SHARE
                           """;

        if (authors.Count == 0) return [];

        var rows = await connection.QueryAsync<(int Id, string LastName, string FirstName, string Note)>(new CommandDefinition(sql,
            new { LastNames = authors.Keys.Select(k => k.Item1).Distinct().ToArray() }, transaction, cancellationToken: token));

        return rows.Where(r => authors.ContainsKey((r.LastName, r.FirstName, r.Note)))
            .ToDictionary(r => (r.LastName, r.FirstName, r.Note), r => r.Id);
    }

    private static async Task<Dictionary<string, int>> ExistingPublishersAsync(IDbConnection connection, IDbTransaction transaction,
        IReadOnlyDictionary<string, PublisherData> publishers, CancellationToken token)
    {
        const string sql = """
                           SELECT p."Id"
                                , lower(p."Name") AS "Name"
                           FROM "unshackled-word"."LibraryPublishers" p
                           WHERE 1=1
                               AND lower(p."Name") = ANY(@Names)
                           ORDER BY p."Id"
                           FOR KEY SHARE
                           """;

        if (publishers.Count == 0) return [];

        var rows = await connection.QueryAsync<(int Id, string Name)>(new CommandDefinition(sql, new { Names = publishers.Keys.ToArray() },
            transaction, cancellationToken: token));

        return rows.ToDictionary(r => r.Name, r => r.Id, StringComparer.Ordinal);
    }

    /// <summary>
    /// The ids of all authors the plan needs and of those it created. Authors are added without the lock of the library, so one may have appeared since
    /// the plan: it is used, not counted.
    /// </summary>
    private static async Task<(Dictionary<(string, string, string), int> All, int[] Created)> AddAuthorsAsync(IDbConnection connection,
        IDbTransaction transaction, LibraryBooksPlan plan, int userId, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."LibraryAuthors" ("LastName", "FirstName", "Note", "CreatedByUserId")
                           SELECT u."LastName", u."FirstName", u."Note", @UserId
                           FROM unnest(@LastNames, @FirstNames, @Notes) WITH ORDINALITY AS u("LastName", "FirstName", "Note", "Position")
                           ORDER BY u."Position"
                           ON CONFLICT DO NOTHING
                           RETURNING "Id"
                           """;

        var all = new Dictionary<(string, string, string), int>(plan.ExistingAuthors);
        var needed = Needed.Authors(plan.NewBooks, plan.Folded);
        var missing = needed.Where(a => !all.ContainsKey(a.Key)).Select(a => a.Value).ToList();
        if (missing.Count == 0) return (all, []);

        var created = (await connection.QueryAsync<int>(new CommandDefinition(sql, new
        {
            LastNames = missing.Select(a => a.LastName).ToArray(),
            FirstNames = missing.Select(a => a.FirstName).ToArray(),
            Notes = missing.Select(a => a.Note).ToArray(),
            UserId = userId,
        }, transaction, cancellationToken: token))).Order().ToArray();

        return (await ExistingAuthorsAsync(connection, transaction, needed, token), created);
    }

    private static async Task<(Dictionary<string, int> All, int[] Created)> AddPublishersAsync(IDbConnection connection, IDbTransaction transaction,
        LibraryBooksPlan plan, int userId, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."LibraryPublishers" ("Name", "Place", "CreatedByUserId")
                           SELECT u."Name", u."Place", @UserId
                           FROM unnest(@Names, @Places) WITH ORDINALITY AS u("Name", "Place", "Position")
                           ORDER BY u."Position"
                           ON CONFLICT DO NOTHING
                           RETURNING "Id"
                           """;

        var all = new Dictionary<string, int>(plan.ExistingPublishers, StringComparer.Ordinal);
        var needed = Needed.Publishers(plan.NewBooks, plan.Folded);
        var missing = needed.Where(p => !all.ContainsKey(p.Key)).Select(p => p.Value).ToList();
        if (missing.Count == 0) return (all, []);

        var created = (await connection.QueryAsync<int>(new CommandDefinition(sql, new
        {
            Names = missing.Select(p => p.Name).ToArray(),
            Places = missing.Select(p => p.Place).ToArray(),
            UserId = userId,
        }, transaction, cancellationToken: token))).Order().ToArray();

        return (await ExistingPublishersAsync(connection, transaction, needed, token), created);
    }

    private sealed class FoldedRow
    {
        public string Text { get; init; } = default!;
        public string Strict { get; init; } = default!;
        public string Loose { get; init; } = default!;
    }

    private sealed class SameBookRow
    {
        public int BookId { get; init; }
        public string Title { get; init; } = default!;
        public int Pages { get; init; }
        public string LastName { get; init; } = default!;
        public string FirstName { get; init; } = default!;
    }
}

/// <summary>Names of a file in the lower case of Postgres: <see cref="Strict"/> as the unique indexes, <see cref="Loose"/> with single spaces.</summary>
public sealed record FoldedTexts(IReadOnlyDictionary<string, string> Strict, IReadOnlyDictionary<string, string> Loose)
{
    public (string, string, string) AuthorKey(AuthorData author) =>
        (Strict[author.LastName], Strict[author.FirstName ?? string.Empty], Strict[author.Note ?? string.Empty]);
}

/// <param name="Books">Every book with its decision, in the order of the file.</param>
/// <param name="NewBooks">Those to add; a caller may shorten the list before adding.</param>
public sealed record LibraryBooksPlan(
    IReadOnlyList<FileBookMatch> Books,
    IReadOnlyList<FileBook> NewBooks,
    FoldedTexts Folded,
    IReadOnlyDictionary<(string, string, string), int> ExistingAuthors,
    IReadOnlyDictionary<string, int> ExistingPublishers)
{
    /// <summary>How many authors <see cref="NewBooks"/> need that are not here.</summary>
    public int NewAuthors => Needed.Authors(NewBooks, Folded).Keys.Count(k => !ExistingAuthors.ContainsKey(k));

    public int NewPublishers => Needed.Publishers(NewBooks, Folded).Keys.Count(k => !ExistingPublishers.ContainsKey(k));
}

/// <summary>The authors and publishers of some books, once each, the same as for the unique indexes: lower case, spaces as they are.</summary>
internal static class Needed
{
    public static Dictionary<(string, string, string), AuthorData> Authors(IReadOnlyList<FileBook> books, FoldedTexts folded)
    {
        var authors = new Dictionary<(string, string, string), AuthorData>();
        foreach (var author in books.SelectMany(b => b.Authors)) authors.TryAdd(folded.AuthorKey(author), author);

        return authors;
    }

    public static Dictionary<string, PublisherData> Publishers(IReadOnlyList<FileBook> books, FoldedTexts folded)
    {
        var publishers = new Dictionary<string, PublisherData>(StringComparer.Ordinal);
        foreach (var publisher in books.Select(b => b.Publisher).OfType<PublisherData>()) publishers.TryAdd(folded.Strict[publisher.Name], publisher);

        return publishers;
    }
}

/// <param name="ByPosition">Id of every added book by its place in the file.</param>
/// <param name="AuthorIds">Created authors only.</param>
/// <param name="PublisherIds">Created publishers only.</param>
public sealed record LibraryBooksAdded(
    IReadOnlyDictionary<int, int> ByPosition,
    IReadOnlyList<int> BookIds,
    IReadOnlyList<int> AuthorIds,
    IReadOnlyList<int> PublisherIds);
