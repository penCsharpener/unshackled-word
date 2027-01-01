using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.Books;

public sealed partial class LibraryRepository
{
    private const string PublisherEntity = "publisher";

    private const string SelectPublisher = """
                                     SELECT x."Id"
                                          , x."Name"
                                          , x."Place"
                                          , x."CreatedByUserId"
                                          , (SELECT count(*)::int4
                                             FROM "unshackled-word"."LibraryBooks" b
                                             WHERE b."PublisherId" = x."Id") AS "BookCount"
                                     FROM "unshackled-word"."LibraryPublishers" x
                                     """;

    // @Pattern: LIKE-escaped "%query%", or null
    private const string PublisherFilter = """
                                     WHERE 1=1
                                         AND (@Pattern::text IS NULL
                                              OR x."Name" ILIKE @Pattern)
                                     """;

    public async Task<IReadOnlyList<LibraryPublisher>> ListPublishersAsync(string? query, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListPublishersAsync(connection, null, query, token);
    }

    public Task<LibraryWrite<LibraryPublisher>> CreatePublisherAsync(LibraryCaller caller, PublisherData data, CancellationToken token = default) =>
        WriteAsync((c, t) => CreatePublisherAsync(c, t, caller, data, token), (c, ex) => PublisherViolationAsync(c, ex, null, data, token), token);

    public Task<LibraryWrite<LibraryPublisher>> UpdatePublisherAsync(int id, LibraryCaller caller, PublisherData data, CancellationToken token = default) =>
        WriteAsync((c, t) => UpdatePublisherAsync(c, t, _adminLog, id, caller, data, token), (c, ex) => PublisherViolationAsync(c, ex, id, data, token), token);

    public Task<LibraryWrite<LibraryPublisher>> DeletePublisherAsync(int id, LibraryCaller caller, CancellationToken token = default) =>
        WriteAsync((c, t) => DeletePublisherAsync(c, t, _adminLog, id, caller, token),
            // The only key that can refuse a delete: a book saved after the check.
            (_, ex) => Task.FromResult(ex.SqlState == PostgresErrorCodes.ForeignKeyViolation
                ? new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.InUse)
                : null),
            token);

    private static async Task<LibraryWrite<LibraryPublisher>?> PublisherViolationAsync(IDbConnection connection, PostgresException ex, int? ownId, PublisherData data,
        CancellationToken token) =>
        ex.ConstraintName == PublisherNameIndex && await FindPublisherAsync(connection, null, ownId, data, token) is { } existing
            ? new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.NameExists, ExistingId: existing)
            : null;

    /// <summary>Names that start with the query come first, so that the limit never cuts off an exact match.</summary>
    public static async Task<IReadOnlyList<LibraryPublisher>> ListPublishersAsync(IDbConnection connection, IDbTransaction? transaction, string? query,
        CancellationToken token = default)
    {
        const string sql = $"""
                            {SelectPublisher}
                            {PublisherFilter}
                            ORDER BY x."Name" ILIKE substr(@Pattern::text, 2) DESC
                                   , lower(x."Name")
                                   , x."Id"
                            LIMIT @Limit
                            """;

        var rows = await connection.QueryAsync<PublisherRow>(new CommandDefinition(sql, new { Pattern = Contains(query), Limit = LibraryRules.MaxNameHits },
            transaction, cancellationToken: token));

        return rows.Select(r => r.ToEntry()).ToList();
    }

    public static async Task<LibraryPublisher?> GetPublisherAsync(IDbConnection connection, IDbTransaction? transaction, int id, CancellationToken token = default,
        bool forUpdate = false)
    {
        var sql = $"""
                   {SelectPublisher}
                   WHERE 1=1
                       AND x."Id" = @Id
                   {(forUpdate ? "FOR UPDATE" : string.Empty)}
                   """;

        var row = await connection.QuerySingleOrDefaultAsync<PublisherRow>(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));

        return row?.ToEntry();
    }

    public static async Task<LibraryWrite<LibraryPublisher>> CreatePublisherAsync(IDbConnection connection, IDbTransaction transaction, LibraryCaller caller,
        PublisherData data, CancellationToken token = default)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."LibraryPublishers" ("Name", "Place", "CreatedByUserId")
                           VALUES (@Name, @Place, @UserId)
                           RETURNING "Id"
                           """;

        if (await FindPublisherAsync(connection, transaction, null, data, token) is { } existing)
        {
            return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.NameExists, ExistingId: existing);
        }

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, new { data.Name, data.Place, caller.UserId }, transaction,
            cancellationToken: token));

        return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.Ok, await GetPublisherAsync(connection, transaction, id, token));
    }

    public static async Task<LibraryWrite<LibraryPublisher>> UpdatePublisherAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, LibraryCaller caller, PublisherData data, CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."LibraryPublishers" x
                           SET "Name" = @Name
                             , "Place" = @Place
                           WHERE 1=1
                               AND x."Id" = @Id
                           """;

        var before = await GetPublisherAsync(connection, transaction, id, token, forUpdate: true);
        if (before is null) return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.NotFound);
        if (!LibraryRules.CanEdit(caller, before.CreatedByUserId)) return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.Forbidden);

        if (await FindPublisherAsync(connection, transaction, id, data, token) is { } existing)
        {
            return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.NameExists, ExistingId: existing);
        }

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id, data.Name, data.Place }, transaction, cancellationToken: token));
        await LogAsync(adminLog, transaction, caller, AdminLogActions.LibraryEntryUpdated, PublisherEntity, id, before.CreatedByUserId, before.Data, data, token);

        return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.Ok, await GetPublisherAsync(connection, transaction, id, token));
    }

    public static async Task<LibraryWrite<LibraryPublisher>> DeletePublisherAsync(IDbConnection connection, IDbTransaction transaction, IAdminLogRepository adminLog,
        int id, LibraryCaller caller, CancellationToken token = default)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."LibraryPublishers" x
                           WHERE 1=1
                               AND x."Id" = @Id
                           """;

        // The foreign key check of the delete reads the books; taken first, like every merge does, so the two cannot deadlock.
        await LockBooksTableAsync(connection, transaction, "ROW SHARE", token);
        var before = await GetPublisherAsync(connection, transaction, id, token, forUpdate: true);
        if (before is null) return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.NotFound);
        if (!LibraryRules.CanEdit(caller, before.CreatedByUserId)) return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.Forbidden);
        // The row is locked, so no new book can refer to it now; the count is read again after the lock.
        if ((await GetPublisherAsync(connection, transaction, id, token))!.BookCount > 0) return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.InUse);

        await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id }, transaction, cancellationToken: token));
        await LogAsync(adminLog, transaction, caller, AdminLogActions.LibraryEntryDeleted, PublisherEntity, id, before.CreatedByUserId, before.Data, null, token);

        return new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.Ok);
    }

    public async Task<LibraryNamePage<LibraryPublisher>> PagePublishersAsync(string? query, int page, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await PagePublishersAsync(connection, null, query, page, token);
    }

    public static async Task<LibraryNamePage<LibraryPublisher>> PagePublishersAsync(IDbConnection connection, IDbTransaction? transaction, string? query,
        int page, CancellationToken token = default)
    {
        const string count = $"""
                              SELECT count(*)::int4
                              FROM "unshackled-word"."LibraryPublishers" x
                              {PublisherFilter}
                              """;

        const string list = $"""
                             {SelectPublisher}
                             {PublisherFilter}
                             ORDER BY lower(x."Name"), x."Id"
                             LIMIT @Limit OFFSET @Offset
                             """;

        var parameters = new { Pattern = Contains(query), Limit = LibraryRules.PageSize, Offset = (page - 1) * LibraryRules.PageSize };
        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(count, parameters, transaction, cancellationToken: token));
        var rows = await connection.QueryAsync<PublisherRow>(new CommandDefinition(list, parameters, transaction, cancellationToken: token));

        return new LibraryNamePage<LibraryPublisher>(rows.Select(r => r.ToEntry()).ToList(), total);
    }

    /// <summary>The other entry with this name, compared like the unique index.</summary>
    private static Task<int?> FindPublisherAsync(IDbConnection connection, IDbTransaction? transaction, int? ownId, PublisherData data, CancellationToken token)
    {
        const string sql = """
                           SELECT x."Id"
                           FROM "unshackled-word"."LibraryPublishers" x
                           WHERE 1=1
                               AND lower(x."Name") = lower(@Name)
                               AND x."Id" IS DISTINCT FROM @OwnId::int4
                           """;

        return connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(sql, new { OwnId = ownId, data.Name, data.Place }, transaction, cancellationToken: token));
    }

    private sealed class PublisherRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = default!;
        public string? Place { get; init; }
        public int CreatedByUserId { get; init; }
        public int BookCount { get; init; }

        public LibraryPublisher ToEntry() => new(Id, new PublisherData(Name, Place), CreatedByUserId, BookCount);
    }
}
