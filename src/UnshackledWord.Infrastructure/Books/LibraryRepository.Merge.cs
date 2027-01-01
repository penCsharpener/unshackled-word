using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.Books;

/// <summary>
/// Merging of duplicates (roadmap 0047.9). Every merge first locks the table of the books in EXCLUSIVE mode: writers of books, starts of readings
/// and new notes wait (reading stays possible), and all of them take that table before any other row, so nothing can deadlock with a merge and two merges run one
/// after the other. Then both entries are locked by ascending id; the second of two opposite merges finds its entry gone and answers NotFound.
/// </summary>
public sealed partial class LibraryRepository
{
    public Task<LibraryWrite<LibraryBook>> MergeBooksAsync(int id, int intoId, LibraryCaller caller, CancellationToken token = default) =>
        WriteAsync((c, t) => MergeBooksAsync(c, t, _adminLog, id, intoId, caller, token), (_, _) => NoAnswer<LibraryBook>(), token);

    public Task<LibraryWrite<LibraryAuthor>> MergeAuthorsAsync(int id, int intoId, LibraryCaller caller, CancellationToken token = default) =>
        WriteAsync((c, t) => MergeAuthorsAsync(c, t, _adminLog, id, intoId, caller, token), (_, _) => NoAnswer<LibraryAuthor>(), token);

    public Task<LibraryWrite<LibraryPublisher>> MergePublishersAsync(int id, int intoId, LibraryCaller caller, CancellationToken token = default) =>
        WriteAsync((c, t) => MergePublishersAsync(c, t, _adminLog, id, intoId, caller, token), (_, _) => NoAnswer<LibraryPublisher>(), token);

    public async Task<LibraryMergeNumbers?> PreviewMergeAsync(LibraryEntryKind kind, int id, int intoId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await PreviewMergeAsync(connection, null, kind, id, intoId, token);
    }

    /// <summary>The locks leave no violation to expect.</summary>
    private static Task<LibraryWrite<T>?> NoAnswer<T>() => Task.FromResult<LibraryWrite<T>?>(null);

    public static async Task<LibraryMergeNumbers?> PreviewMergeAsync(IDbConnection connection, IDbTransaction? transaction, LibraryEntryKind kind, int id,
        int intoId, CancellationToken token = default)
    {
        const string bookNumbers = """
                                   SELECT (SELECT count(*)::int4 FROM "unshackled-word"."BookReadings" r WHERE r."BookId" = @Id) AS "Readings"
                                        , (SELECT count(*)::int4 FROM "unshackled-word"."LibraryBookIsbns" i WHERE i."BookId" = @Id) AS "Isbns"
                                        , (SELECT count(*)::int4 FROM "unshackled-word"."BookNotes" n WHERE n."BookId" = @Id) AS "Notes"
                                   """;

        switch (kind)
        {
            case LibraryEntryKind.Book:
            {
                var from = await GetBookAsync(connection, transaction, id, token);
                var into = await GetBookAsync(connection, transaction, intoId, token);
                if (from is null || into is null) return null;

                var (readings, isbns, notes) = await connection.QuerySingleAsync<(int, int, int)>(
                    new CommandDefinition(bookNumbers, new { Id = id }, transaction, cancellationToken: token));
                var refusal = await BookRefusalAsync(connection, transaction, from, into, token);

                return new LibraryMergeNumbers(null, readings, isbns, refusal, notes);
            }
            case LibraryEntryKind.Author:
            {
                var from = await GetAuthorAsync(connection, transaction, id, token);

                return from is null || await GetAuthorAsync(connection, transaction, intoId, token) is null
                    ? null
                    : new LibraryMergeNumbers(from.BookCount, null, null);
            }
            default:
            {
                var from = await GetPublisherAsync(connection, transaction, id, token);

                return from is null || await GetPublisherAsync(connection, transaction, intoId, token) is null
                    ? null
                    : new LibraryMergeNumbers(from.BookCount, null, null);
            }
        }
    }

    public static async Task<LibraryWrite<LibraryBook>> MergeBooksAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, int intoId, LibraryCaller caller, CancellationToken token = default)
    {
        const string lockBooks = """
                                 SELECT b."Id"
                                 FROM "unshackled-word"."LibraryBooks" b
                                 WHERE 1=1
                                     AND b."Id" = ANY(@Ids)
                                 ORDER BY b."Id"
                                 FOR UPDATE
                                 """;

        // Keeps a reading from being reopened or deleted between the check and the move.
        const string lockReadings = """
                                    SELECT r."Id"
                                    FROM "unshackled-word"."BookReadings" r
                                    WHERE 1=1
                                        AND r."BookId" = ANY(@Ids)
                                    ORDER BY r."Id"
                                    FOR UPDATE
                                    """;

        const string times = """
                             SELECT b."CreatedAt"
                                  , b."UpdatedAt"
                             FROM "unshackled-word"."LibraryBooks" b
                             WHERE 1=1
                                 AND b."Id" = @Id
                             """;

        const string moveReadings = """
                                    UPDATE "unshackled-word"."BookReadings" r
                                    SET "BookId" = @IntoId
                                    WHERE 1=1
                                        AND r."BookId" = @Id
                                    RETURNING r."Id"
                                    """;

        // All of them, also past the limit of notes per user and book. UpdatedAt stays: an edit that is open in a browser can still be saved.
        const string moveNotes = """
                                 UPDATE "unshackled-word"."BookNotes" n
                                 SET "BookId" = @IntoId
                                 WHERE 1=1
                                     AND n."BookId" = @Id
                                 RETURNING n."Id"
                                 """;

        const string moveIsbns = """
                                 UPDATE "unshackled-word"."LibraryBookIsbns" i
                                 SET "BookId" = @IntoId
                                 WHERE 1=1
                                     AND i."BookId" = @Id
                                 """;

        // The author rows go with it (cascade).
        const string delete = """
                              DELETE FROM "unshackled-word"."LibraryBooks" b
                              WHERE 1=1
                                  AND b."Id" = @Id
                              """;

        if (MergeRefusal<LibraryBook>(caller, id, intoId) is { } refused) return refused;

        await LockBooksTableAsync(connection, transaction, "EXCLUSIVE", token);
        var ids = new { Ids = new[] { id, intoId } };
        var locked = await connection.QueryAsync<int>(new CommandDefinition(lockBooks, ids, transaction, cancellationToken: token));
        if (locked.Count() != 2) return new LibraryWrite<LibraryBook>(LibraryWriteStatus.NotFound);
        await connection.QueryAsync<int>(new CommandDefinition(lockReadings, ids, transaction, cancellationToken: token));

        var from = (await GetBookAsync(connection, transaction, id, token))!;
        var into = (await GetBookAsync(connection, transaction, intoId, token))!;
        var refusal = await BookRefusalAsync(connection, transaction, from, into, token);
        if (refusal != LibraryWriteStatus.Ok) return new LibraryWrite<LibraryBook>(refusal);

        var (createdAt, updatedAt) = await connection.QuerySingleAsync<(DateTime, DateTime)>(
            new CommandDefinition(times, new { Id = id }, transaction, cancellationToken: token));

        var parameters = new { Id = id, IntoId = intoId };
        var readingIds = (await connection.QueryAsync<int>(new CommandDefinition(moveReadings, parameters, transaction, cancellationToken: token)))
            .Order().ToList();
        var noteIds = (await connection.QueryAsync<Guid>(new CommandDefinition(moveNotes, parameters, transaction, cancellationToken: token)))
            .Order().ToList();
        await connection.ExecuteAsync(new CommandDefinition(moveIsbns, parameters, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(delete, parameters, transaction, cancellationToken: token));

        var data = from.Data;
        var before = new
        {
            data.Title,
            data.Subtitle,
            data.AuthorIds,
            from.Authors,
            data.PublisherId,
            from.Publisher,
            data.FirstPage,
            data.LastPage,
            data.Year,
            data.Edition,
            data.Description,
            data.Isbns,
            from.CreatedByUserId,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
        };
        await LogMergeAsync(adminLog, transaction, caller, from.CreatedByUserId,
            new { entity = BookEntity, id, intoId, before, readingIds, noteIds }, token);

        return new LibraryWrite<LibraryBook>(LibraryWriteStatus.Ok, await GetBookAsync(connection, transaction, intoId, token));
    }

    public static async Task<LibraryWrite<LibraryAuthor>> MergeAuthorsAsync(IDbConnection connection, IDbTransaction transaction,
        IAdminLogRepository adminLog, int id, int intoId, LibraryCaller caller, CancellationToken token = default)
    {
        const string lockAuthors = """
                                   SELECT a."Id"
                                   FROM "unshackled-word"."LibraryAuthors" a
                                   WHERE 1=1
                                       AND a."Id" = ANY(@Ids)
                                   ORDER BY a."Id"
                                   FOR UPDATE
                                   """;

        // IntoPosition is set where the book names both authors
        const string named = """
                             SELECT d."BookId"
                                  , d."Position"::int4 AS "Position"
                                  , k."Position"::int4 AS "IntoPosition"
                             FROM "unshackled-word"."LibraryBookAuthors" d
                                 LEFT JOIN "unshackled-word"."LibraryBookAuthors" k ON k."BookId" = d."BookId" AND k."AuthorId" = @IntoId
                             WHERE 1=1
                                 AND d."AuthorId" = @Id
                             ORDER BY d."BookId"
                             """;

        const string move = """
                            UPDATE "unshackled-word"."LibraryBookAuthors" k
                            SET "Position" = d."Position"
                            FROM "unshackled-word"."LibraryBookAuthors" d
                            WHERE 1=1
                                AND d."BookId" = k."BookId"
                                AND d."AuthorId" = @Id
                                AND k."AuthorId" = @IntoId
                                AND d."Position" < k."Position";

                            DELETE FROM "unshackled-word"."LibraryBookAuthors" d
                            USING "unshackled-word"."LibraryBookAuthors" k
                            WHERE 1=1
                                AND d."AuthorId" = @Id
                                AND k."BookId" = d."BookId"
                                AND k."AuthorId" = @IntoId;

                            UPDATE "unshackled-word"."LibraryBookAuthors" d
                            SET "AuthorId" = @IntoId
                            WHERE 1=1
                                AND d."AuthorId" = @Id;
                            """;

        const string closeGaps = """
                                 UPDATE "unshackled-word"."LibraryBookAuthors" ba
                                 SET "Position" = n."Position"
                                 FROM (SELECT x."BookId"
                                            , x."AuthorId"
                                            , (row_number() OVER (PARTITION BY x."BookId" ORDER BY x."Position", x."AuthorId"))::int2 AS "Position"
                                       FROM "unshackled-word"."LibraryBookAuthors" x
                                       WHERE x."BookId" = ANY(@BookIds)) n
                                 WHERE 1=1
                                     AND ba."BookId" = n."BookId"
                                     AND ba."AuthorId" = n."AuthorId"
                                     AND ba."Position" <> n."Position"
                                 """;

        const string delete = """
                              DELETE FROM "unshackled-word"."LibraryAuthors" a
                              WHERE 1=1
                                  AND a."Id" = @Id
                              """;

        if (MergeRefusal<LibraryAuthor>(caller, id, intoId) is { } refused) return refused;

        await LockBooksTableAsync(connection, transaction, "EXCLUSIVE", token);
        var locked = await connection.QueryAsync<int>(
            new CommandDefinition(lockAuthors, new { Ids = new[] { id, intoId } }, transaction, cancellationToken: token));
        if (locked.Count() != 2) return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.NotFound);

        var before = (await GetAuthorAsync(connection, transaction, id, token))!;
        var parameters = new { Id = id, IntoId = intoId };
        var rows = (await connection.QueryAsync<NamedRow>(new CommandDefinition(named, parameters, transaction, cancellationToken: token))).AsList();
        var doubled = rows.Where(r => r.IntoPosition is not null).ToList();

        await connection.ExecuteAsync(new CommandDefinition(move, parameters, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(closeGaps, new { BookIds = doubled.Select(r => r.BookId).ToArray() }, transaction,
            cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(delete, parameters, transaction, cancellationToken: token));

        await LogMergeAsync(adminLog, transaction, caller, before.CreatedByUserId, new
        {
            entity = AuthorEntity,
            id,
            intoId,
            before = new { before.Data.LastName, before.Data.FirstName, before.Data.Note, before.CreatedByUserId },
            bookIds = rows.Select(r => r.BookId).ToList(),
            doubled,
        }, token);

        return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.Ok, await GetAuthorAsync(connection, transaction, intoId, token));
    }

    public static async Task<LibraryWrite<LibraryPublisher>> MergePublishersAsync(IDbConnection connection, IDbTransaction transaction,
        IAdminLogRepository adminLog, int id, int intoId, LibraryCaller caller, CancellationToken token = default)
    {
        const string lockPublishers = """
                                      SELECT p."Id"
                                      FROM "unshackled-word"."LibraryPublishers" p
                                      WHERE 1=1
                                          AND p."Id" = ANY(@Ids)
                                      ORDER BY p."Id"
                                      FOR UPDATE
                                      """;

        const string move = """
                            UPDATE "unshackled-word"."LibraryBooks" b
                            SET "PublisherId" = @IntoId
                            WHERE 1=1
                                AND b."PublisherId" = @Id
                            RETURNING b."Id"
                            """;

        const string delete = """
                              DELETE FROM "unshackled-word"."LibraryPublishers" p
                              WHERE 1=1
                                  AND p."Id" = @Id
                              """;

        if (MergeRefusal<LibraryPublisher>(caller, id, intoId) is { } refused) return refused;

        await LockBooksTableAsync(connection, transaction, "EXCLUSIVE", token);
        var locked = await connection.QueryAsync<int>(
            new CommandDefinition(lockPublishers, new { Ids = new[] { id, intoId } }, transaction, cancellationToken: token));
        if (locked.Count() != 2) return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.NotFound);

        var before = (await GetPublisherAsync(connection, transaction, id, token))!;
        var parameters = new { Id = id, IntoId = intoId };
        var bookIds = (await connection.QueryAsync<int>(new CommandDefinition(move, parameters, transaction, cancellationToken: token))).Order().ToList();
        await connection.ExecuteAsync(new CommandDefinition(delete, parameters, transaction, cancellationToken: token));

        await LogMergeAsync(adminLog, transaction, caller, before.CreatedByUserId, new
        {
            entity = PublisherEntity,
            id,
            intoId,
            before = new { before.Data.Name, before.Data.Place, before.CreatedByUserId },
            bookIds,
        }, token);

        return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.Ok, await GetPublisherAsync(connection, transaction, intoId, token));
    }

    private static LibraryWrite<T>? MergeRefusal<T>(LibraryCaller caller, int id, int intoId)
    {
        if (!caller.IsMaintainer) return new LibraryWrite<T>(LibraryWriteStatus.Forbidden);

        return id == intoId ? new LibraryWrite<T>(LibraryWriteStatus.SameEntry) : null;
    }

    /// <summary>Other page numbers are another edition; two open readings of one user cannot become one.</summary>
    private static async Task<LibraryWriteStatus> BookRefusalAsync(IDbConnection connection, IDbTransaction? transaction, LibraryBook from, LibraryBook into,
        CancellationToken token)
    {
        const string bothOpen = """
                                SELECT EXISTS (SELECT 1
                                               FROM "unshackled-word"."BookReadings" f
                                                   JOIN "unshackled-word"."BookReadings" i ON i."UserId" = f."UserId"
                                               WHERE f."BookId" = @Id
                                                   AND i."BookId" = @IntoId
                                                   AND f."State" = 'open'
                                                   AND i."State" = 'open')
                                """;

        if ((from.Data.FirstPage, from.Data.LastPage) != (into.Data.FirstPage, into.Data.LastPage)) return LibraryWriteStatus.PagesDiffer;

        return await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(bothOpen, new { from.Id, IntoId = into.Id }, transaction, cancellationToken: token))
            ? LibraryWriteStatus.BothReading
            : LibraryWriteStatus.Ok;
    }

    /// <summary>Held until the transaction ends. <paramref name="mode"/> is a fixed text of this class.</summary>
    internal static Task<int> LockBooksTableAsync(IDbConnection connection, IDbTransaction transaction, string mode, CancellationToken token) =>
        connection.ExecuteAsync(new CommandDefinition($"""LOCK TABLE "unshackled-word"."LibraryBooks" IN {mode} MODE""", transaction: transaction,
            cancellationToken: token));

    /// <summary>Always, also for the maintainer's own entries: a merge cannot be undone and is repaired by hand from these details.</summary>
    private static Task LogMergeAsync(IAdminLogRepository adminLog, IDbTransaction transaction, LibraryCaller caller, int createdByUserId, object details,
        CancellationToken token) =>
        adminLog.AppendAsync(new AdminLogEntry(caller.UserId, AdminLogActions.LibraryEntryMerged, createdByUserId,
            DetailsJson: JsonSerializer.Serialize(details, Json)), transaction, token);

    private sealed record NamedRow
    {
        public int BookId { get; init; }
        public int Position { get; init; }
        public int? IntoPosition { get; init; }
    }
}
