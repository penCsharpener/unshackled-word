using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.Models.Publications;

namespace UnshackledWord.Infrastructure.Books;

public sealed partial class LibraryRepository
{
    private const string BookEntity = "book";

    private const string SelectBook = """
                                      SELECT b."Id"
                                           , b."Title"
                                           , b."Subtitle"
                                           , b."PublisherId"
                                           , p."Name" AS "PublisherName"
                                           , p."Place" AS "PublisherPlace"
                                           , b."FirstPage"
                                           , b."LastPage"
                                           , b."Year"::int4 AS "Year"
                                           , b."Edition"
                                           , b."Description"
                                           , b."CreatedByUserId"
                                           , ARRAY(SELECT i."Isbn13"::text
                                                   FROM "unshackled-word"."LibraryBookIsbns" i
                                                   WHERE i."BookId" = b."Id"
                                                   ORDER BY i."Isbn13") AS "Isbns"
                                      FROM "unshackled-word"."LibraryBooks" b
                                          LEFT JOIN "unshackled-word"."LibraryPublishers" p ON p."Id" = b."PublisherId"
                                      """;

    // @Pattern: LIKE-escaped "%query%"; @Isbn: the query as ISBN-13, or null; @IsbnPart: "%digits%" of a partly typed ISBN, or null
    private const string BookFilter = """
                                      WHERE 1=1
                                          AND (@Pattern::text IS NULL
                                               OR b."Title" ILIKE @Pattern
                                               OR b."Subtitle" ILIKE @Pattern
                                               OR p."Name" ILIKE @Pattern
                                               OR EXISTS (SELECT 1
                                                          FROM "unshackled-word"."LibraryBookAuthors" ba
                                                              JOIN "unshackled-word"."LibraryAuthors" a ON a."Id" = ba."AuthorId"
                                                          WHERE ba."BookId" = b."Id"
                                                              AND (concat_ws(' ', a."FirstName", a."LastName") ILIKE @Pattern
                                                                   OR concat_ws(', ', a."LastName", a."FirstName") ILIKE @Pattern))
                                               OR EXISTS (SELECT 1
                                                          FROM "unshackled-word"."LibraryBookIsbns" i
                                                          WHERE i."BookId" = b."Id"
                                                              AND (i."Isbn13" = @Isbn::text OR i."Isbn13" LIKE @IsbnPart::text)))
                                      """;

    public async Task<LibraryBookPage> ListBooksAsync(string? query, int page, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListBooksAsync(connection, null, query, page, token);
    }

    public async Task<LibraryBook?> GetBookAsync(int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetBookAsync(connection, null, id, token);
    }

    public async Task<LibraryBook?> GetBookByIsbnAsync(string isbn13, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetBookByIsbnAsync(connection, null, isbn13, token);
    }

    public Task<LibraryWrite<LibraryBook>> CreateBookAsync(LibraryCaller caller, BookData data, CancellationToken token = default) =>
        WriteAsync((c, t) => CreateBookAsync(c, t, caller, data, token), (c, ex) => BookViolationAsync(c, ex, null, data, token), token);

    public Task<LibraryWrite<LibraryBook>> UpdateBookAsync(int id, LibraryCaller caller, BookData data, CancellationToken token = default) =>
        WriteAsync((c, t) => UpdateBookAsync(c, t, _adminLog, id, caller, data, token), (c, ex) => BookViolationAsync(c, ex, id, data, token), token);

    public Task<LibraryWrite<LibraryBook>> DeleteBookAsync(int id, LibraryCaller caller, CancellationToken token = default) =>
        WriteAsync((c, t) => DeleteBookAsync(c, t, _adminLog, id, caller, token),
            // The only keys that can refuse a delete: a reading started or a note written after the check.
            (_, ex) => Task.FromResult(ex.SqlState == PostgresErrorCodes.ForeignKeyViolation
                ? new LibraryWrite<LibraryBook>(LibraryWriteStatus.InUse)
                : null),
            token);

    private static async Task<LibraryWrite<LibraryBook>?> BookViolationAsync(IDbConnection connection, PostgresException ex, int? ownId, BookData data,
        CancellationToken token)
    {
        if (ex.ConstraintName == IsbnKey && await FindIsbnConflictAsync(connection, null, ownId, data.Isbns, token) is { } conflict)
        {
            return new LibraryWrite<LibraryBook>(LibraryWriteStatus.IsbnInUse, Conflict: conflict);
        }

        return ex.ConstraintName switch
        {
            "LibraryBookAuthors_LibraryAuthors_FK" => new LibraryWrite<LibraryBook>(LibraryWriteStatus.UnknownAuthor),
            "LibraryBooks_LibraryPublishers_FK" => new LibraryWrite<LibraryBook>(LibraryWriteStatus.UnknownPublisher),
            _ => null,
        };
    }

    public static async Task<LibraryBookPage> ListBooksAsync(IDbConnection connection, IDbTransaction? transaction, string? query, int page,
        CancellationToken token = default)
    {
        const string count = $"""
                              SELECT count(*)::int4
                              FROM "unshackled-word"."LibraryBooks" b
                                  LEFT JOIN "unshackled-word"."LibraryPublishers" p ON p."Id" = b."PublisherId"
                              {BookFilter}
                              """;

        const string list = $"""
                             {SelectBook}
                             {BookFilter}
                             ORDER BY lower(b."Title"), b."Id"
                             LIMIT @Limit OFFSET @Offset
                             """;

        string? isbn = null;
        string? isbnPart = null;
        if (query is not null)
        {
            if (Isbn.TryNormalize(query, out var isbn13) == IsbnError.None)
            {
                isbn = isbn13;
            }
            else
            {
                var digits = query.Replace("-", string.Empty).Replace(" ", string.Empty);
                if (digits.Length >= 4 && digits.All(char.IsAsciiDigit)) isbnPart = Contains(digits);
            }
        }

        var parameters = new
        {
            Pattern = Contains(query),
            Isbn = isbn,
            IsbnPart = isbnPart,
            Limit = LibraryRules.PageSize,
            Offset = (page - 1) * LibraryRules.PageSize,
        };

        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(count, parameters, transaction, cancellationToken: token));
        var rows = (await connection.QueryAsync<BookRow>(new CommandDefinition(list, parameters, transaction, cancellationToken: token))).AsList();

        return new LibraryBookPage(await WithAuthorsAsync(connection, transaction, rows, token), total);
    }

    public static async Task<LibraryBook?> GetBookAsync(IDbConnection connection, IDbTransaction? transaction, int id, CancellationToken token = default)
    {
        const string sql = $"""
                            {SelectBook}
                            WHERE 1=1
                                AND b."Id" = @Id
                            """;

        var rows = (await connection.QueryAsync<BookRow>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token))).AsList();

        return (await WithAuthorsAsync(connection, transaction, rows, token)).SingleOrDefault();
    }

    public static async Task<LibraryBook?> GetBookByIsbnAsync(IDbConnection connection, IDbTransaction? transaction, string isbn13,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT i."BookId"
                           FROM "unshackled-word"."LibraryBookIsbns" i
                           WHERE 1=1
                               AND i."Isbn13" = @Isbn13
                           """;

        var id = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(sql, new { Isbn13 = isbn13 }, transaction, cancellationToken: token));

        return id is { } bookId ? await GetBookAsync(connection, transaction, bookId, token) : null;
    }

    public static async Task<LibraryWrite<LibraryBook>> CreateBookAsync(IDbConnection connection, IDbTransaction transaction, LibraryCaller caller,
        BookData data, CancellationToken token = default)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."LibraryBooks"
                               ("Title", "Subtitle", "PublisherId", "FirstPage", "LastPage", "Year", "Edition", "Description", "CreatedByUserId")
                           VALUES
                               (@Title, @Subtitle, @PublisherId, @FirstPage, @LastPage, @Year, @Edition, @Description, @UserId)
                           RETURNING "Id"
                           """;

        await LockBooksTableAsync(connection, transaction, "ROW SHARE", token);
        if (await CheckBookAsync(connection, transaction, null, data, token) is { } refusal) return refusal;

        var parameters = Fields(data);
        parameters.Add("UserId", caller.UserId);

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, parameters, transaction, cancellationToken: token));
        await InsertAuthorsAndIsbnsAsync(connection, transaction, id, data, token);

        return new LibraryWrite<LibraryBook>(LibraryWriteStatus.Ok, await GetBookAsync(connection, transaction, id, token));
    }

    public static async Task<LibraryWrite<LibraryBook>> UpdateBookAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, LibraryCaller caller, BookData data, CancellationToken token = default)
    {
        const string update = """
                              UPDATE "unshackled-word"."LibraryBooks" b
                              SET "Title" = @Title
                                , "Subtitle" = @Subtitle
                                , "PublisherId" = @PublisherId
                                , "FirstPage" = @FirstPage
                                , "LastPage" = @LastPage
                                , "Year" = @Year
                                , "Edition" = @Edition
                                , "Description" = @Description
                                , "UpdatedAt" = now()
                              WHERE 1=1
                                  AND b."Id" = @Id
                              """;

        const string deleteChildren = """
                                      DELETE FROM "unshackled-word"."LibraryBookAuthors" ba
                                      WHERE 1=1
                                          AND ba."BookId" = @Id;
                                      DELETE FROM "unshackled-word"."LibraryBookIsbns" i
                                      WHERE 1=1
                                          AND i."BookId" = @Id;
                                      """;

        var before = await LockBookAsync(connection, transaction, id, token);
        if (before is null) return new LibraryWrite<LibraryBook>(LibraryWriteStatus.NotFound);
        if (!LibraryRules.CanEdit(caller, before.CreatedByUserId)) return new LibraryWrite<LibraryBook>(LibraryWriteStatus.Forbidden);
        if (await CheckBookAsync(connection, transaction, id, data, token) is { } refusal) return refusal;

        var parameters = Fields(data);
        parameters.Add("Id", id);

        await connection.ExecuteAsync(new CommandDefinition(update, parameters, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(deleteChildren, new { Id = id }, transaction, cancellationToken: token));
        await InsertAuthorsAndIsbnsAsync(connection, transaction, id, data, token);

        var after = (await GetBookAsync(connection, transaction, id, token))!;
        await LogAsync(adminLog, transaction, caller, AdminLogActions.LibraryEntryUpdated, BookEntity, id, before.CreatedByUserId, before.Data, after.Data,
            token);

        return new LibraryWrite<LibraryBook>(LibraryWriteStatus.Ok, after);
    }

    public static async Task<LibraryWrite<LibraryBook>> DeleteBookAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, LibraryCaller caller, CancellationToken token = default)
    {
        const string inUse = """
                             SELECT EXISTS (SELECT 1
                                            FROM "unshackled-word"."BookReadings" r
                                            WHERE r."BookId" = @Id)
                                 OR EXISTS (SELECT 1
                                            FROM "unshackled-word"."BookNotes" n
                                            WHERE n."BookId" = @Id)
                             """;

        const string delete = """
                              DELETE FROM "unshackled-word"."LibraryBooks" b
                              WHERE 1=1
                                  AND b."Id" = @Id
                              """;

        var before = await LockBookAsync(connection, transaction, id, token);
        if (before is null) return new LibraryWrite<LibraryBook>(LibraryWriteStatus.NotFound);
        if (!LibraryRules.CanEdit(caller, before.CreatedByUserId)) return new LibraryWrite<LibraryBook>(LibraryWriteStatus.Forbidden);

        if (await connection.ExecuteScalarAsync<bool>(new CommandDefinition(inUse, new { Id = id }, transaction, cancellationToken: token)))
        {
            return new LibraryWrite<LibraryBook>(LibraryWriteStatus.InUse);
        }

        await connection.ExecuteAsync(new CommandDefinition(delete, new { Id = id }, transaction, cancellationToken: token));
        await LogAsync(adminLog, transaction, caller, AdminLogActions.LibraryEntryDeleted, BookEntity, id, before.CreatedByUserId, before.Data, null, token);

        return new LibraryWrite<LibraryBook>(LibraryWriteStatus.Ok);
    }

    /// <summary>The book, its row locked until the transaction ends.</summary>
    private static async Task<LibraryBook?> LockBookAsync(IDbConnection connection, IDbTransaction transaction, int id, CancellationToken token)
    {
        const string sql = """
                           SELECT b."Id"
                           FROM "unshackled-word"."LibraryBooks" b
                           WHERE 1=1
                               AND b."Id" = @Id
                           FOR UPDATE
                           """;

        var locked = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return locked is null ? null : await GetBookAsync(connection, transaction, id, token);
    }

    /// <summary>Null when authors and publisher exist (locked against deletion) and no ISBN belongs to another book.</summary>
    private static async Task<LibraryWrite<LibraryBook>?> CheckBookAsync(IDbConnection connection, IDbTransaction transaction, int? ownId, BookData data,
        CancellationToken token)
    {
        const string authors = """
                               SELECT a."Id"
                               FROM "unshackled-word"."LibraryAuthors" a
                               WHERE 1=1
                                   AND a."Id" = ANY(@Ids)
                               ORDER BY a."Id"
                               FOR KEY SHARE
                               """;

        const string publisher = """
                                 SELECT p."Id"
                                 FROM "unshackled-word"."LibraryPublishers" p
                                 WHERE 1=1
                                     AND p."Id" = @Id
                                 FOR KEY SHARE
                                 """;

        var found = await connection.QueryAsync<int>(new CommandDefinition(authors, new { Ids = data.AuthorIds.ToArray() }, transaction,
            cancellationToken: token));
        if (found.Count() != data.AuthorIds.Count) return new LibraryWrite<LibraryBook>(LibraryWriteStatus.UnknownAuthor);

        if (data.PublisherId is { } publisherId
            && await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(publisher, new { Id = publisherId }, transaction,
                cancellationToken: token)) is null)
        {
            return new LibraryWrite<LibraryBook>(LibraryWriteStatus.UnknownPublisher);
        }

        return await FindIsbnConflictAsync(connection, transaction, ownId, data.Isbns, token) is { } conflict
            ? new LibraryWrite<LibraryBook>(LibraryWriteStatus.IsbnInUse, Conflict: conflict)
            : null;
    }

    private static async Task<LibraryIsbnConflict?> FindIsbnConflictAsync(IDbConnection connection, IDbTransaction? transaction, int? ownId,
        IReadOnlyList<string> isbns, CancellationToken token)
    {
        const string sql = """
                           SELECT i."Isbn13"::text AS "Isbn13"
                                , b."Id" AS "BookId"
                                , b."Title"
                           FROM "unshackled-word"."LibraryBookIsbns" i
                               JOIN "unshackled-word"."LibraryBooks" b ON b."Id" = i."BookId"
                           WHERE 1=1
                               AND i."Isbn13" = ANY(@Isbns)
                               AND i."BookId" IS DISTINCT FROM @OwnId::int4
                           ORDER BY i."Isbn13"
                           LIMIT 1
                           """;

        if (isbns.Count == 0) return null;

        return await connection.QuerySingleOrDefaultAsync<LibraryIsbnConflict>(new CommandDefinition(sql,
            new { Isbns = isbns.ToArray(), OwnId = ownId }, transaction, cancellationToken: token));
    }

    /// <summary>The ISBNs in sorted order, so that two writers of the same ISBNs wait for each other instead of deadlocking.</summary>
    private static async Task InsertAuthorsAndIsbnsAsync(IDbConnection connection, IDbTransaction transaction, int id, BookData data,
        CancellationToken token)
    {
        const string authors = """
                               INSERT INTO "unshackled-word"."LibraryBookAuthors" ("BookId", "AuthorId", "Position")
                               SELECT @Id, u."AuthorId", u."Position"::int2
                               FROM unnest(@Ids) WITH ORDINALITY AS u("AuthorId", "Position")
                               """;

        const string isbns = """
                             INSERT INTO "unshackled-word"."LibraryBookIsbns" ("Isbn13", "BookId")
                             SELECT u."Isbn13", @Id
                             FROM unnest(@Isbns) AS u("Isbn13")
                             ORDER BY u."Isbn13"
                             """;

        await connection.ExecuteAsync(new CommandDefinition(authors, new { Id = id, Ids = data.AuthorIds.ToArray() }, transaction,
            cancellationToken: token));

        if (data.Isbns.Count == 0) return;
        await connection.ExecuteAsync(new CommandDefinition(isbns, new { Id = id, Isbns = data.Isbns.ToArray() }, transaction, cancellationToken: token));
    }

    private static DynamicParameters Fields(BookData data)
    {
        var parameters = new DynamicParameters();
        parameters.Add("Title", data.Title);
        parameters.Add("Subtitle", data.Subtitle, DbType.String);
        parameters.Add("PublisherId", data.PublisherId, DbType.Int32);
        parameters.Add("FirstPage", data.FirstPage);
        parameters.Add("LastPage", data.LastPage);
        parameters.Add("Year", (short?)data.Year, DbType.Int16);
        parameters.Add("Edition", data.Edition, DbType.String);
        parameters.Add("Description", data.Description, DbType.String);

        return parameters;
    }

    private static async Task<IReadOnlyList<LibraryBook>> WithAuthorsAsync(IDbConnection connection, IDbTransaction? transaction,
        IReadOnlyList<BookRow> rows, CancellationToken token)
    {
        const string sql = """
                           SELECT ba."BookId"
                                , a."Id"
                                , a."LastName"
                                , a."FirstName"
                                , a."Note"
                           FROM "unshackled-word"."LibraryBookAuthors" ba
                               JOIN "unshackled-word"."LibraryAuthors" a ON a."Id" = ba."AuthorId"
                           WHERE 1=1
                               AND ba."BookId" = ANY(@Ids)
                           ORDER BY ba."BookId", ba."Position"
                           """;

        if (rows.Count == 0) return [];

        var authors = (await connection.QueryAsync<BookAuthorRow>(new CommandDefinition(sql, new { Ids = rows.Select(r => r.Id).ToArray() }, transaction,
            cancellationToken: token))).ToLookup(a => a.BookId);

        return rows.Select(r => r.ToBook(authors[r.Id].Select(a => new LibraryAuthorName(a.Id, a.LastName, a.FirstName, a.Note)).ToList())).ToList();
    }

    private sealed class BookAuthorRow
    {
        public int BookId { get; init; }
        public int Id { get; init; }
        public string LastName { get; init; } = default!;
        public string? FirstName { get; init; }
        public string? Note { get; init; }
    }

    private sealed class BookRow
    {
        public int Id { get; init; }
        public string Title { get; init; } = default!;
        public string? Subtitle { get; init; }
        public int? PublisherId { get; init; }
        public string? PublisherName { get; init; }
        public string? PublisherPlace { get; init; }
        public int FirstPage { get; init; }
        public int LastPage { get; init; }
        public int? Year { get; init; }
        public string? Edition { get; init; }
        public string? Description { get; init; }
        public int CreatedByUserId { get; init; }
        public string[] Isbns { get; init; } = [];

        public LibraryBook ToBook(IReadOnlyList<LibraryAuthorName> authors) => new(
            Id,
            new BookData(Title, Subtitle, authors.Select(a => a.Id).ToList(), PublisherId, FirstPage, LastPage, Year, Edition, Description, Isbns),
            authors,
            PublisherId is { } publisherId ? new LibraryPublisherName(publisherId, PublisherName!, PublisherPlace) : null,
            CreatedByUserId);
    }
}
