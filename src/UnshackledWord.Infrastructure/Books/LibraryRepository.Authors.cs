using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.Books;

public sealed partial class LibraryRepository
{
    private const string AuthorEntity = "author";

    private const string SelectAuthor = """
                                     SELECT x."Id"
                                          , x."LastName"
                                          , x."FirstName"
                                          , x."Note"
                                          , x."CreatedByUserId"
                                          , (SELECT count(*)::int4
                                             FROM "unshackled-word"."LibraryBookAuthors" ba
                                             WHERE ba."AuthorId" = x."Id") AS "BookCount"
                                     FROM "unshackled-word"."LibraryAuthors" x
                                     """;

    // @Pattern: LIKE-escaped "%query%", or null
    private const string AuthorFilter = """
                                     WHERE 1=1
                                         AND (@Pattern::text IS NULL
                                              OR concat_ws(' ', x."FirstName", x."LastName") ILIKE @Pattern
                                              OR concat_ws(', ', x."LastName", x."FirstName") ILIKE @Pattern)
                                     """;

    public async Task<IReadOnlyList<LibraryAuthor>> ListAuthorsAsync(string? query, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAuthorsAsync(connection, null, query, token);
    }

    public Task<LibraryWrite<LibraryAuthor>> CreateAuthorAsync(LibraryCaller caller, AuthorData data, CancellationToken token = default) =>
        WriteAsync((c, t) => CreateAuthorAsync(c, t, caller, data, token), (c, ex) => AuthorViolationAsync(c, ex, null, data, token), token);

    public Task<LibraryWrite<LibraryAuthor>> UpdateAuthorAsync(int id, LibraryCaller caller, AuthorData data, CancellationToken token = default) =>
        WriteAsync((c, t) => UpdateAuthorAsync(c, t, _adminLog, id, caller, data, token), (c, ex) => AuthorViolationAsync(c, ex, id, data, token), token);

    public Task<LibraryWrite<LibraryAuthor>> DeleteAuthorAsync(int id, LibraryCaller caller, CancellationToken token = default) =>
        WriteAsync((c, t) => DeleteAuthorAsync(c, t, _adminLog, id, caller, token),
            // The only key that can refuse a delete: a book saved after the check.
            (_, ex) => Task.FromResult(ex.SqlState == PostgresErrorCodes.ForeignKeyViolation
                ? new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.InUse)
                : null),
            token);

    private static async Task<LibraryWrite<LibraryAuthor>?> AuthorViolationAsync(IDbConnection connection, PostgresException ex, int? ownId, AuthorData data,
        CancellationToken token) =>
        ex.ConstraintName == AuthorNameIndex && await FindAuthorAsync(connection, null, ownId, data, token) is { } existing
            ? new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.NameExists, ExistingId: existing)
            : null;

    /// <summary>Names that start with the query come first, so that the limit never cuts off an exact match.</summary>
    public static async Task<IReadOnlyList<LibraryAuthor>> ListAuthorsAsync(IDbConnection connection, IDbTransaction? transaction, string? query,
        CancellationToken token = default)
    {
        const string sql = $"""
                            {SelectAuthor}
                            {AuthorFilter}
                            ORDER BY (concat_ws(', ', x."LastName", x."FirstName") ILIKE substr(@Pattern::text, 2)
                                      OR concat_ws(' ', x."FirstName", x."LastName") ILIKE substr(@Pattern::text, 2)) DESC
                                   , lower(x."LastName")
                                   , lower(x."FirstName")
                                   , x."Id"
                            LIMIT @Limit
                            """;

        var rows = await connection.QueryAsync<AuthorRow>(new CommandDefinition(sql, new { Pattern = Contains(query), Limit = LibraryRules.MaxNameHits },
            transaction, cancellationToken: token));

        return rows.Select(r => r.ToEntry()).ToList();
    }

    public static async Task<LibraryAuthor?> GetAuthorAsync(IDbConnection connection, IDbTransaction? transaction, int id, CancellationToken token = default,
        bool forUpdate = false)
    {
        var sql = $"""
                   {SelectAuthor}
                   WHERE 1=1
                       AND x."Id" = @Id
                   {(forUpdate ? "FOR UPDATE" : string.Empty)}
                   """;

        var row = await connection.QuerySingleOrDefaultAsync<AuthorRow>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return row?.ToEntry();
    }

    public static async Task<LibraryWrite<LibraryAuthor>> CreateAuthorAsync(IDbConnection connection, IDbTransaction transaction, LibraryCaller caller,
        AuthorData data, CancellationToken token = default)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."LibraryAuthors" ("LastName", "FirstName", "Note", "CreatedByUserId")
                           VALUES (@LastName, @FirstName, @Note, @UserId)
                           RETURNING "Id"
                           """;

        if (await FindAuthorAsync(connection, transaction, null, data, token) is { } existing)
        {
            return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.NameExists, ExistingId: existing);
        }

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, new { data.LastName, data.FirstName, data.Note, caller.UserId }, transaction,
            cancellationToken: token));

        return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.Ok, await GetAuthorAsync(connection, transaction, id, token));
    }

    public static async Task<LibraryWrite<LibraryAuthor>> UpdateAuthorAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, LibraryCaller caller, AuthorData data, CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."LibraryAuthors" x
                           SET "LastName" = @LastName
                             , "FirstName" = @FirstName
                             , "Note" = @Note
                           WHERE 1=1
                               AND x."Id" = @Id
                           """;

        var before = await GetAuthorAsync(connection, transaction, id, token, forUpdate: true);
        if (before is null) return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.NotFound);
        if (!LibraryRules.CanEdit(caller, before.CreatedByUserId)) return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.Forbidden);

        if (await FindAuthorAsync(connection, transaction, id, data, token) is { } existing)
        {
            return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.NameExists, ExistingId: existing);
        }

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id, data.LastName, data.FirstName, data.Note }, transaction, cancellationToken: token));
        await LogAsync(adminLog, transaction, caller, AdminLogActions.LibraryEntryUpdated, AuthorEntity, id, before.CreatedByUserId, before.Data, data, token);

        return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.Ok, await GetAuthorAsync(connection, transaction, id, token));
    }

    public static async Task<LibraryWrite<LibraryAuthor>> DeleteAuthorAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, LibraryCaller caller, CancellationToken token = default)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."LibraryAuthors" x
                           WHERE 1=1
                               AND x."Id" = @Id
                           """;

        // The foreign key check of the delete reads the books; taken first, like every merge does, so the two cannot deadlock.
        await LockBooksTableAsync(connection, transaction, "ROW SHARE", token);
        var before = await GetAuthorAsync(connection, transaction, id, token, forUpdate: true);
        if (before is null) return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.NotFound);
        if (!LibraryRules.CanEdit(caller, before.CreatedByUserId)) return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.Forbidden);
        // The row is locked, so no new book can refer to it now; the count is read again after the lock.
        if ((await GetAuthorAsync(connection, transaction, id, token))!.BookCount > 0) return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.InUse);

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));
        await LogAsync(adminLog, transaction, caller, AdminLogActions.LibraryEntryDeleted, AuthorEntity, id, before.CreatedByUserId, before.Data, null, token);

        return new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.Ok);
    }

    public async Task<LibraryNamePage<LibraryAuthor>> PageAuthorsAsync(string? query, int page, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await PageAuthorsAsync(connection, null, query, page, token);
    }

    public static async Task<LibraryNamePage<LibraryAuthor>> PageAuthorsAsync(IDbConnection connection, IDbTransaction? transaction, string? query,
        int page, CancellationToken token = default)
    {
        const string count = $"""
                              SELECT count(*)::int4
                              FROM "unshackled-word"."LibraryAuthors" x
                              {AuthorFilter}
                              """;

        const string list = $"""
                             {SelectAuthor}
                             {AuthorFilter}
                             ORDER BY lower(x."LastName"), lower(x."FirstName"), x."Id"
                             LIMIT @Limit OFFSET @Offset
                             """;

        var parameters = new { Pattern = Contains(query), Limit = LibraryRules.PageSize, Offset = (page - 1) * LibraryRules.PageSize };
        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(count, parameters, transaction, cancellationToken: token));
        var rows = await connection.QueryAsync<AuthorRow>(new CommandDefinition(list, parameters, transaction, cancellationToken: token));

        return new LibraryNamePage<LibraryAuthor>(rows.Select(r => r.ToEntry()).ToList(), total);
    }

    /// <summary>The other entry with this name, compared like the unique index.</summary>
    private static Task<int?> FindAuthorAsync(IDbConnection connection, IDbTransaction? transaction, int? ownId, AuthorData data, CancellationToken token)
    {
        const string sql = """
                           SELECT x."Id"
                           FROM "unshackled-word"."LibraryAuthors" x
                           WHERE 1=1
                               AND lower(x."LastName") = lower(@LastName)
                               AND lower(coalesce(x."FirstName", '')) = lower(coalesce(@FirstName, ''))
                               AND lower(coalesce(x."Note", '')) = lower(coalesce(@Note, ''))
                               AND x."Id" IS DISTINCT FROM @OwnId::int4
                           """;

        return connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(sql, new { OwnId = ownId, data.LastName, data.FirstName, data.Note }, transaction, cancellationToken: token));
    }

    private sealed class AuthorRow
    {
        public int Id { get; init; }
        public string LastName { get; init; } = default!;
        public string? FirstName { get; init; }
        public string? Note { get; init; }
        public int CreatedByUserId { get; init; }
        public int BookCount { get; init; }

        public LibraryAuthor ToEntry() => new(Id, new AuthorData(LastName, FirstName, Note), CreatedByUserId, BookCount);
    }
}
