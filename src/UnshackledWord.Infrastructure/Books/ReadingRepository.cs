using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Infrastructure.Dashboard;

namespace UnshackledWord.Infrastructure.Books;

/// <summary>
/// Dapper access to the readings and their entries (roadmap 0047.4 and 0047.5, migration 0092). The instance methods open a connection (and a transaction for a write); the static
/// ones run on a given connection and transaction so the database tests can roll back. Days travel as the number of days since 0001-01-01
/// (<see cref="DateOnly.DayNumber"/>).
/// </summary>
public sealed class ReadingRepository : IReadingRepository
{
    private readonly IDbConnectionFactory _factory;

    public ReadingRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<StoredReading>> ListAsync(int userId, string? state, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, userId, state, token);
    }

    public async Task<StoredReading?> GetAsync(int userId, int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetAsync(connection, null, userId, id, token);
    }

    public async Task<BookReadingReference?> FindForBookAsync(int userId, int bookId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await FindForBookAsync(connection, null, userId, bookId, token);
    }

    public async Task<ReadingWrite> CreateAsync(int userId, NewReading reading, string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var result = await CreateAsync(connection, transaction, userId, reading, timeZone, now, token);
        if (result.Status == ReadingWriteStatus.Ok) transaction.Commit();

        return result;
    }

    public async Task<ReadingWrite> UpdateAsync(int userId, int id, ReadingChange change, string timeZone, DateTimeOffset now,
        CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        try
        {
            using var transaction = connection.BeginTransaction();
            var result = await UpdateAsync(connection, transaction, userId, id, change, timeZone, now, token);
            if (result.Status == ReadingWriteStatus.Ok) transaction.Commit();

            return result;
        }
        // Another request opened a reading of the book between the check and the write (BookReadings_Open_UQ).
        catch (PostgresException ex) when (ex is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "BookReadings_Open_UQ" })
        {
            var reading = await GetAsync(connection, null, userId, id, token);
            if (reading is null) throw;

            return new ReadingWrite(ReadingWriteStatus.OpenExists, OpenId: await FindOpenAsync(connection, null, userId, reading.Book.Id, token));
        }
    }

    public async Task<bool> DeleteAsync(int userId, int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await DeleteAsync(connection, null, userId, id, token);
    }

    public async Task<DateOnly> TodayAsync(string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await TodayAsync(connection, null, timeZone, now, token);
    }

    public Task<ReadingWrite> AddEntryAsync(int userId, int id, ReadingEntryData entry, string timeZone, DateTimeOffset now,
        CancellationToken token = default) =>
        InTransactionAsync((c, t) => AddEntryAsync(c, t, userId, id, entry, timeZone, now, token), token);

    public Task<ReadingWrite> UpdateEntryAsync(int userId, int id, int entryId, ReadingEntryData entry, string timeZone, DateTimeOffset now,
        CancellationToken token = default) =>
        InTransactionAsync((c, t) => UpdateEntryAsync(c, t, userId, id, entryId, entry, timeZone, now, token), token);

    public Task<ReadingWrite> DeleteEntryAsync(int userId, int id, int entryId, CancellationToken token = default) =>
        InTransactionAsync((c, t) => DeleteEntryAsync(c, t, userId, id, entryId, token), token);

    public static async Task<ReadingWrite> AddEntryAsync(IDbConnection connection, IDbTransaction transaction, int userId, int id,
        ReadingEntryData entry, string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."BookReadingEntries" ("ReadingId", "ReadOn", "FromPage", "ToPage")
                           VALUES
                               (@Id, DATE '0001-01-01' + @ReadDay::int4, @From, @To)
                           """;

        var refused = await CheckEntryAsync(connection, transaction, userId, id, entry, timeZone, now, token);
        if (refused != ReadingWriteStatus.Ok) return new ReadingWrite(refused);

        await connection.ExecuteAsync(new CommandDefinition(sql,
            new { Id = id, ReadDay = entry.ReadOn?.DayNumber, entry.Pages.From, entry.Pages.To }, transaction, cancellationToken: token));

        return new ReadingWrite(ReadingWriteStatus.Ok, await GetAsync(connection, transaction, userId, id, token));
    }

    public static async Task<ReadingWrite> UpdateEntryAsync(IDbConnection connection, IDbTransaction transaction, int userId, int id, int entryId,
        ReadingEntryData entry, string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        const string sql = """
                           UPDATE "unshackled-word"."BookReadingEntries" e
                           SET "ReadOn" = DATE '0001-01-01' + @ReadDay::int4
                             , "FromPage" = @From
                             , "ToPage" = @To
                           WHERE 1=1
                               AND e."Id" = @EntryId
                               AND e."ReadingId" = @Id
                           """;

        var refused = await CheckEntryAsync(connection, transaction, userId, id, entry, timeZone, now, token);
        if (refused != ReadingWriteStatus.Ok) return new ReadingWrite(refused);

        var changed = await connection.ExecuteAsync(new CommandDefinition(sql,
            new { Id = id, EntryId = entryId, ReadDay = entry.ReadOn?.DayNumber, entry.Pages.From, entry.Pages.To }, transaction,
            cancellationToken: token));

        return changed == 0
            ? new ReadingWrite(ReadingWriteStatus.NotFound)
            : new ReadingWrite(ReadingWriteStatus.Ok, await GetAsync(connection, transaction, userId, id, token));
    }

    public static async Task<ReadingWrite> DeleteEntryAsync(IDbConnection connection, IDbTransaction transaction, int userId, int id, int entryId,
        CancellationToken token = default)
    {
        const string sql = """
                           DELETE FROM "unshackled-word"."BookReadingEntries" e
                           WHERE 1=1
                               AND e."Id" = @EntryId
                               AND e."ReadingId" = @Id
                           """;

        if (!await LockAsync(connection, transaction, userId, id, token)) return new ReadingWrite(ReadingWriteStatus.NotFound);
        if ((await GetAsync(connection, transaction, userId, id, token))!.State != ReadingStates.Open)
        {
            return new ReadingWrite(ReadingWriteStatus.Closed);
        }

        var deleted = await connection.ExecuteAsync(
            new CommandDefinition(sql, new { Id = id, EntryId = entryId }, transaction, cancellationToken: token));

        return deleted == 0
            ? new ReadingWrite(ReadingWriteStatus.NotFound)
            : new ReadingWrite(ReadingWriteStatus.Ok, await GetAsync(connection, transaction, userId, id, token));
    }

    public static Task<IReadOnlyList<StoredReading>> ListAsync(IDbConnection connection, IDbTransaction? transaction, int userId, string? state,
        CancellationToken token = default) => QueryAsync(connection, transaction, userId, null, state, token);

    public static async Task<StoredReading?> GetAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int id,
        CancellationToken token = default) => (await QueryAsync(connection, transaction, userId, id, null, token)).SingleOrDefault();

    public static Task<BookReadingReference?> FindForBookAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int bookId,
        CancellationToken token = default)
    {
        const string sql = """
                           SELECT r."Id"
                                , r."State"::text AS "State"
                           FROM "unshackled-word"."BookReadings" r
                           WHERE 1=1
                               AND r."UserId" = @UserId
                               AND r."BookId" = @BookId
                           ORDER BY r."State" <> 'open'
                                  , r."ClosedOn" DESC
                                  , r."Id" DESC
                           LIMIT 1
                           """;

        return connection.QuerySingleOrDefaultAsync<BookReadingReference?>(
            new CommandDefinition(sql, new { UserId = userId, BookId = bookId }, transaction, cancellationToken: token));
    }

    public static async Task<ReadingWrite> CreateAsync(IDbConnection connection, IDbTransaction transaction, int userId, NewReading reading,
        string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        // The share lock keeps the book from being deleted until the reading is stored.
        const string book = """
                            SELECT b."FirstPage" AS "From"
                                 , b."LastPage" AS "To"
                            FROM "unshackled-word"."LibraryBooks" b
                            WHERE 1=1
                                AND b."Id" = @BookId
                            FOR KEY SHARE
                            """;

        // A concurrent start of the same book waits on the partial unique index and then inserts nothing.
        const string insert = """
                              INSERT INTO "unshackled-word"."BookReadings" ("UserId", "BookId", "FromPage", "ToPage", "DueDate", "State", "ClosedOn")
                              VALUES
                                  (@UserId, @BookId, @From, @To, DATE '0001-01-01' + @DueDay::int4, @State, DATE '0001-01-01' + @ClosedDay::int4)
                              ON CONFLICT ("UserId", "BookId") WHERE "State" = 'open' DO NOTHING
                              RETURNING "Id"
                              """;

        var pages = await connection.QuerySingleOrDefaultAsync<PageRange>(
            new CommandDefinition(book, new { reading.BookId }, transaction, cancellationToken: token));
        if (pages is null) return new ReadingWrite(ReadingWriteStatus.UnknownBook);

        if (await FindOpenAsync(connection, transaction, userId, reading.BookId, token) is { } open)
        {
            return new ReadingWrite(ReadingWriteStatus.OpenExists, OpenId: open);
        }

        if (ReadingRules.StartRange(pages, reading.FromPage, reading.ToPage) is not { } range) return new ReadingWrite(ReadingWriteStatus.OutsideBook);

        DateOnly? closedOn = reading.State == ReadingStates.Open ? null : await TodayAsync(connection, transaction, timeZone, now, token);

        var id = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(insert, new
        {
            UserId = userId,
            reading.BookId,
            range.From,
            range.To,
            DueDay = reading.DueDate?.DayNumber,
            reading.State,
            ClosedDay = closedOn?.DayNumber,
        }, transaction, cancellationToken: token));

        return id is { } created
            ? new ReadingWrite(ReadingWriteStatus.Ok, await GetAsync(connection, transaction, userId, created, token))
            : new ReadingWrite(ReadingWriteStatus.OpenExists, OpenId: await FindOpenAsync(connection, transaction, userId, reading.BookId, token));
    }

    public static async Task<ReadingWrite> UpdateAsync(IDbConnection connection, IDbTransaction transaction, int userId, int id, ReadingChange change,
        string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        const string update = """
                              UPDATE "unshackled-word"."BookReadings" r
                              SET "FromPage" = @From
                                , "ToPage" = @To
                                , "DueDate" = DATE '0001-01-01' + @DueDay::int4
                                , "State" = @State
                                , "ClosedOn" = DATE '0001-01-01' + @ClosedDay::int4
                              WHERE 1=1
                                  AND r."Id" = @Id
                                  AND r."UserId" = @UserId
                              """;

        if (!await LockAsync(connection, transaction, userId, id, token)) return new ReadingWrite(ReadingWriteStatus.NotFound);

        var before = (await GetAsync(connection, transaction, userId, id, token))!;
        var today = await TodayAsync(connection, transaction, timeZone, now, token);
        var decision = ReadingRules.Change(new ReadingCurrent(new PageRange(before.FromPage, before.ToPage), before.State, before.ClosedOn),
            new PageRange(before.Book.FirstPage, before.Book.LastPage), change, today);
        if (decision.Status != ReadingWriteStatus.Ok) return new ReadingWrite(decision.Status);

        if (change.State == ReadingStates.Open && before.State != ReadingStates.Open
            && await FindOpenAsync(connection, transaction, userId, before.Book.Id, token) is { } open)
        {
            return new ReadingWrite(ReadingWriteStatus.OpenExists, OpenId: open);
        }

        await connection.ExecuteAsync(new CommandDefinition(update, new
        {
            Id = id,
            UserId = userId,
            change.Pages.From,
            change.Pages.To,
            DueDay = change.DueDate?.DayNumber,
            change.State,
            ClosedDay = decision.ClosedOn?.DayNumber,
        }, transaction, cancellationToken: token));

        return new ReadingWrite(ReadingWriteStatus.Ok, await GetAsync(connection, transaction, userId, id, token));
    }

    public static async Task<bool> DeleteAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int id,
        CancellationToken token = default)
    {
        // Entries and goal memberships go with it (cascade).
        const string sql = """
                           DELETE FROM "unshackled-word"."BookReadings" r
                           WHERE 1=1
                               AND r."Id" = @Id
                               AND r."UserId" = @UserId
                           """;

        return await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id, UserId = userId }, transaction, cancellationToken: token)) > 0;
    }

    private async Task<ReadingWrite> InTransactionAsync(Func<IDbConnection, IDbTransaction, Task<ReadingWrite>> write, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var result = await write(connection, transaction);
        if (result.Status == ReadingWriteStatus.Ok) transaction.Commit();

        return result;
    }

    /// <summary>Locks the user's reading until the transaction ends, so that its state and range stay as checked.</summary>
    private static async Task<bool> LockAsync(IDbConnection connection, IDbTransaction transaction, int userId, int id, CancellationToken token)
    {
        const string sql = """
                           SELECT r."Id"
                           FROM "unshackled-word"."BookReadings" r
                           WHERE 1=1
                               AND r."Id" = @Id
                               AND r."UserId" = @UserId
                           FOR UPDATE
                           """;

        return await connection.QuerySingleOrDefaultAsync<int?>(
            new CommandDefinition(sql, new { Id = id, UserId = userId }, transaction, cancellationToken: token)) is not null;
    }

    private static async Task<ReadingWriteStatus> CheckEntryAsync(IDbConnection connection, IDbTransaction transaction, int userId, int id,
        ReadingEntryData entry, string timeZone, DateTimeOffset now, CancellationToken token)
    {
        if (!await LockAsync(connection, transaction, userId, id, token)) return ReadingWriteStatus.NotFound;

        var reading = (await GetAsync(connection, transaction, userId, id, token))!;
        var current = new ReadingCurrent(new PageRange(reading.FromPage, reading.ToPage), reading.State, reading.ClosedOn);

        return ReadingRules.Entry(current, entry, await TodayAsync(connection, transaction, timeZone, now, token));
    }

    private static Task<int?> FindOpenAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int bookId, CancellationToken token)
    {
        const string sql = """
                           SELECT r."Id"
                           FROM "unshackled-word"."BookReadings" r
                           WHERE 1=1
                               AND r."UserId" = @UserId
                               AND r."BookId" = @BookId
                               AND r."State" = 'open'
                           """;

        return connection.QuerySingleOrDefaultAsync<int?>(
            new CommandDefinition(sql, new { UserId = userId, BookId = bookId }, transaction, cancellationToken: token));
    }

    private static async Task<DateOnly> TodayAsync(IDbConnection connection, IDbTransaction? transaction, string timeZone, DateTimeOffset now,
        CancellationToken token)
    {
        const string sql = """
                           SELECT ((@Now AT TIME ZONE @TimeZone)::date - DATE '0001-01-01')::int4
                           """;

        var parameters = new { Now = now.ToUniversalTime(), TimeZone = PostgresTimeZone.CurrentName(timeZone) };

        return DateOnly.FromDayNumber(
            await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, parameters, transaction, cancellationToken: token)));
    }

    private static async Task<IReadOnlyList<StoredReading>> QueryAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int? id,
        string? state, CancellationToken token)
    {
        const string sql = """
                           SELECT r."Id"
                                , r."State"::text AS "State"
                                , r."FromPage"
                                , r."ToPage"
                                , (r."DueDate" - DATE '0001-01-01')::int4 AS "DueDay"
                                , (r."ClosedOn" - DATE '0001-01-01')::int4 AS "ClosedDay"
                                , r."CreatedAt"
                                , b."Id" AS "BookId"
                                , b."Title"
                                , b."Subtitle"
                                , b."FirstPage"
                                , b."LastPage"
                           FROM "unshackled-word"."BookReadings" r
                               JOIN "unshackled-word"."LibraryBooks" b ON b."Id" = r."BookId"
                           WHERE 1=1
                               AND r."UserId" = @UserId
                               AND (@Id::int4 IS NULL OR r."Id" = @Id)
                               AND (@State::text IS NULL OR r."State" = @State)
                           ORDER BY r."State" <> 'open'
                                  , CASE WHEN r."State" = 'open'
                                         THEN COALESCE((SELECT max(e."CreatedAt")
                                                        FROM "unshackled-word"."BookReadingEntries" e
                                                        WHERE e."ReadingId" = r."Id"), r."CreatedAt")
                                    END DESC
                                  , r."ClosedOn" DESC
                                  , r."Id" DESC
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

        const string entries = """
                               SELECT e."ReadingId"
                                    , e."Id"
                                    , (e."ReadOn" - DATE '0001-01-01')::int4 AS "ReadDay"
                                    , e."FromPage"
                                    , e."ToPage"
                               FROM "unshackled-word"."BookReadingEntries" e
                               WHERE 1=1
                                   AND e."ReadingId" = ANY(@Ids)
                               ORDER BY e."ReadingId"
                                      , e."Id"
                               """;

        var rows = (await connection.QueryAsync<ReadingRow>(
            new CommandDefinition(sql, new { UserId = userId, Id = id, State = state }, transaction, cancellationToken: token))).AsList();
        if (rows.Count == 0) return [];

        var names = (await connection.QueryAsync<AuthorRow>(
                new CommandDefinition(authors, new { Ids = rows.Select(r => r.BookId).Distinct().ToArray() }, transaction, cancellationToken: token)))
            .ToLookup(a => a.BookId, a => new BookAuthorResponse(a.Id, a.LastName, a.FirstName, a.Note));

        var read = (await connection.QueryAsync<EntryRow>(
                new CommandDefinition(entries, new { Ids = rows.Select(r => r.Id).ToArray() }, transaction, cancellationToken: token)))
            .ToLookup(e => e.ReadingId, e => new StoredEntry(e.Id, Day(e.ReadDay), e.FromPage, e.ToPage));

        return rows.Select(r => new StoredReading(r.Id, r.State, r.FromPage, r.ToPage, Day(r.DueDay), Day(r.ClosedDay),
                new DateTimeOffset(DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc)),
                new ReadingBookResponse(r.BookId, r.Title, r.Subtitle, names[r.BookId].ToList(), r.FirstPage, r.LastPage), read[r.Id].ToList()))
            .ToList();
    }

    private static DateOnly? Day(int? dayNumber) => dayNumber is { } number ? DateOnly.FromDayNumber(number) : null;

    private sealed record ReadingRow
    {
        public int Id { get; init; }
        public string State { get; init; } = string.Empty;
        public int FromPage { get; init; }
        public int ToPage { get; init; }
        public int? DueDay { get; init; }
        public int? ClosedDay { get; init; }
        public DateTime CreatedAt { get; init; }
        public int BookId { get; init; }
        public string Title { get; init; } = string.Empty;
        public string? Subtitle { get; init; }
        public int FirstPage { get; init; }
        public int LastPage { get; init; }
    }

    private sealed record EntryRow
    {
        public int ReadingId { get; init; }
        public int Id { get; init; }
        public int? ReadDay { get; init; }
        public int FromPage { get; init; }
        public int ToPage { get; init; }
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
