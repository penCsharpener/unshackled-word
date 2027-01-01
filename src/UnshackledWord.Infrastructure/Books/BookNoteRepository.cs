using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Infrastructure.Books;

/// <summary>
/// Dapper access to the notes on library books (roadmap 0047.13, migration 0093). As in <see cref="ReadingRepository"/>, the instance methods open a
/// connection (and a transaction for a write) and the static ones run on a given connection and transaction. Lock order: the table <c>LibraryBooks</c>
/// first, then the notes (see <c>LibraryRepository.Merge</c>).
/// </summary>
public sealed class BookNoteRepository : IBookNoteRepository
{
    /// <summary>First key of the advisory lock per user that keeps two new notes from both being number 500.</summary>
    public const int LockClass = 470_013;

    private const string Columns =
        """n."Id", n."BookId", n."FromPage", n."ToPage", n."Line"::int4 AS "Line", n."BodyMarkdown", n."CreatedAt", n."UpdatedAt" """;

    private readonly IDbConnectionFactory _factory;

    public BookNoteRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<StoredBookNote>> ListAsync(int userId, int bookId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, userId, bookId, token);
    }

    public async Task<IReadOnlyList<BookWithNotesResponse>> ListBooksAsync(int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListBooksAsync(connection, null, userId, token);
    }

    public Task<BookNoteWrite> CreateAsync(int userId, int bookId, BookNoteData note, CancellationToken token = default) =>
        InTransactionAsync((c, t) => CreateAsync(c, t, userId, bookId, note, token), token);

    public Task<BookNoteWrite> UpdateAsync(int userId, Guid id, BookNoteData note, DateTimeOffset loadedUpdatedAt, CancellationToken token = default) =>
        InTransactionAsync((c, t) => UpdateAsync(c, t, userId, id, note, loadedUpdatedAt, token), token);

    public async Task<bool> DeleteAsync(int userId, Guid id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await DeleteAsync(connection, null, userId, id, token);
    }

    public static async Task<IReadOnlyList<StoredBookNote>> ListAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int bookId,
        CancellationToken token = default)
    {
        const string sql = $"""
                            SELECT {Columns}
                            FROM "unshackled-word"."BookNotes" n
                            WHERE 1=1
                                AND n."UserId" = @UserId
                                AND n."BookId" = @BookId
                            ORDER BY n."FromPage" NULLS FIRST
                                   , n."Line" NULLS FIRST
                                   , n."ToPage" NULLS FIRST
                                   , n."CreatedAt"
                                   , n."Id"
                            """;

        var rows = await connection.QueryAsync<NoteRow>(
            new CommandDefinition(sql, new { UserId = userId, BookId = bookId }, transaction, cancellationToken: token));

        return rows.Select(r => r.ToNote()).ToList();
    }

    /// <summary>All notes of the user, for the file of the own data.</summary>
    public static async Task<IReadOnlyList<StoredBookNote>> ListAllAsync(IDbConnection connection, IDbTransaction transaction, int userId,
        CancellationToken token = default)
    {
        const string sql = $"""
                            SELECT {Columns}
                            FROM "unshackled-word"."BookNotes" n
                            WHERE 1=1
                                AND n."UserId" = @UserId
                            ORDER BY n."BookId"
                                   , n."CreatedAt"
                                   , n."Id"
                            """;

        var rows = await connection.QueryAsync<NoteRow>(
            new CommandDefinition(sql, new { UserId = userId }, transaction, cancellationToken: token));

        return rows.Select(r => r.ToNote()).ToList();
    }

    public static async Task<IReadOnlyList<BookWithNotesResponse>> ListBooksAsync(IDbConnection connection, IDbTransaction? transaction, int userId,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT b."Id"
                                , b."Title"
                                , b."Subtitle"
                                , n."Notes"
                           FROM (SELECT x."BookId"
                                      , count(*)::int4 AS "Notes"
                                 FROM "unshackled-word"."BookNotes" x
                                 WHERE x."UserId" = @UserId
                                 GROUP BY x."BookId") n
                               JOIN "unshackled-word"."LibraryBooks" b ON b."Id" = n."BookId"
                           ORDER BY lower(b."Title")
                                  , b."Id"
                           """;

        const string authors = """
                               SELECT ba."BookId"
                                    , a."Id"
                                    , a."LastName"
                                    , a."FirstName"
                                    , a."Note"
                               FROM "unshackled-word"."LibraryBookAuthors" ba
                                   JOIN "unshackled-word"."LibraryAuthors" a ON a."Id" = ba."AuthorId"
                               WHERE 1=1
                                   AND ba."BookId" = ANY(@Ids)
                               ORDER BY ba."BookId"
                                      , ba."Position"
                               """;

        var rows = (await connection.QueryAsync<BookRow>(
            new CommandDefinition(sql, new { UserId = userId }, transaction, cancellationToken: token))).AsList();
        if (rows.Count == 0) return [];

        var names = (await connection.QueryAsync<AuthorRow>(
                new CommandDefinition(authors, new { Ids = rows.Select(r => r.Id).ToArray() }, transaction, cancellationToken: token)))
            .ToLookup(a => a.BookId, a => new BookAuthorResponse(a.Id, a.LastName, a.FirstName, a.Note));

        return rows.Select(r => new BookWithNotesResponse(r.Id, r.Title, r.Subtitle, names[r.Id].ToList(), r.Notes)).ToList();
    }

    public static async Task<BookNoteWrite> CreateAsync(IDbConnection connection, IDbTransaction transaction, int userId, int bookId, BookNoteData note,
        CancellationToken token = default)
    {
        // Takes the table in ROW SHARE mode, so it waits for a merge, and keeps the book from being deleted until the note is stored.
        const string book = """
                            SELECT b."Id"
                            FROM "unshackled-word"."LibraryBooks" b
                            WHERE 1=1
                                AND b."Id" = @BookId
                            FOR KEY SHARE
                            """;

        const string count = """
                             SELECT count(*)::int4
                             FROM "unshackled-word"."BookNotes" n
                             WHERE 1=1
                                 AND n."UserId" = @UserId
                                 AND n."BookId" = @BookId
                             """;

        const string insert = $"""
                               INSERT INTO "unshackled-word"."BookNotes" AS n
                                   ("UserId", "BookId", "FromPage", "ToPage", "Line", "BodyMarkdown", "CreatedAt", "UpdatedAt")
                               SELECT @UserId, @BookId, @FromPage::int4, @ToPage::int4, @Line::int2, @BodyMarkdown, t."Now", t."Now"
                               FROM clock_timestamp() AS t("Now")
                               RETURNING {Columns}
                               """;

        var found = await connection.QuerySingleOrDefaultAsync<int?>(
            new CommandDefinition(book, new { BookId = bookId }, transaction, cancellationToken: token));
        if (found is null) return new BookNoteWrite(BookNoteWriteStatus.UnknownBook);

        await connection.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(@LockClass, @UserId)", new { LockClass, UserId = userId },
            transaction, cancellationToken: token));
        var stored = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(count, new { UserId = userId, BookId = bookId }, transaction, cancellationToken: token));
        if (stored >= BookNoteRules.MaxNotesPerBook) return new BookNoteWrite(BookNoteWriteStatus.TooMany);

        var row = await connection.QuerySingleAsync<NoteRow>(new CommandDefinition(insert,
            new { UserId = userId, BookId = bookId, note.FromPage, note.ToPage, note.Line, note.BodyMarkdown }, transaction, cancellationToken: token));

        return new BookNoteWrite(BookNoteWriteStatus.Ok, row.ToNote());
    }

    public static async Task<BookNoteWrite> UpdateAsync(IDbConnection connection, IDbTransaction transaction, int userId, Guid id, BookNoteData note,
        DateTimeOffset loadedUpdatedAt, CancellationToken token = default)
    {
        const string stored = """
                              SELECT n."UpdatedAt"
                              FROM "unshackled-word"."BookNotes" n
                              WHERE 1=1
                                  AND n."UserId" = @UserId
                                  AND n."Id" = @Id
                              FOR UPDATE
                              """;

        // Always later than before, also when the clock was set back, so that an older copy never fits again.
        const string update = $"""
                               UPDATE "unshackled-word"."BookNotes" n
                               SET "FromPage" = @FromPage::int4
                                 , "ToPage" = @ToPage::int4
                                 , "Line" = @Line::int2
                                 , "BodyMarkdown" = @BodyMarkdown
                                 , "UpdatedAt" = GREATEST(clock_timestamp(), n."UpdatedAt" + interval '1 microsecond')
                               WHERE 1=1
                                   AND n."UserId" = @UserId
                                   AND n."Id" = @Id
                               RETURNING {Columns}
                               """;

        var updatedAt = await connection.QuerySingleOrDefaultAsync<DateTime?>(
            new CommandDefinition(stored, new { UserId = userId, Id = id }, transaction, cancellationToken: token));
        if (updatedAt is null) return new BookNoteWrite(BookNoteWriteStatus.NotFound);
        if (Utc(updatedAt.Value) != loadedUpdatedAt) return new BookNoteWrite(BookNoteWriteStatus.Changed);

        var row = await connection.QuerySingleAsync<NoteRow>(new CommandDefinition(update,
            new { UserId = userId, Id = id, note.FromPage, note.ToPage, note.Line, note.BodyMarkdown }, transaction, cancellationToken: token));

        return new BookNoteWrite(BookNoteWriteStatus.Ok, row.ToNote());
    }

    public static async Task<bool> DeleteAsync(IDbConnection connection, IDbTransaction? transaction, int userId, Guid id,
        CancellationToken token = default)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."BookNotes" n
                           WHERE 1=1
                               AND n."UserId" = @UserId
                               AND n."Id" = @Id
                           """;

        return await connection.ExecuteAsync(new CommandDefinition(sql, new { UserId = userId, Id = id }, transaction, cancellationToken: token)) > 0;
    }

    private async Task<BookNoteWrite> InTransactionAsync(Func<IDbConnection, IDbTransaction, Task<BookNoteWrite>> write, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var result = await write(connection, transaction);
        if (result.Status == BookNoteWriteStatus.Ok) transaction.Commit();

        return result;
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed class NoteRow
    {
        public Guid Id { get; init; }
        public int BookId { get; init; }
        public int? FromPage { get; init; }
        public int? ToPage { get; init; }
        public int? Line { get; init; }
        public string BodyMarkdown { get; init; } = string.Empty;
        public DateTime CreatedAt { get; init; }
        public DateTime UpdatedAt { get; init; }

        public StoredBookNote ToNote() => new(Id, BookId, new BookNoteData(FromPage, ToPage, Line, BodyMarkdown), Utc(CreatedAt), Utc(UpdatedAt));
    }

    private sealed record BookRow
    {
        public int Id { get; init; }
        public string Title { get; init; } = string.Empty;
        public string? Subtitle { get; init; }
        public int Notes { get; init; }
    }

    private sealed record AuthorRow
    {
        public int BookId { get; init; }
        public int Id { get; init; }
        public string LastName { get; init; } = string.Empty;
        public string? FirstName { get; init; }
        public string? Note { get; init; }
    }
}
