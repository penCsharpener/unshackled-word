using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;

namespace UnshackledWord.Infrastructure.Books;

/// <summary>
/// Dapper access to the study goals (roadmap 0047.7, migration 0092). The readings are read and started by <see cref="ReadingRepository"/>. As there, the
/// instance methods open a connection (and a transaction for a write) and the static ones run on a given connection and transaction.
/// </summary>
public sealed class StudyGoalRepository : IStudyGoalRepository
{
    private readonly IDbConnectionFactory _factory;

    public StudyGoalRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<IReadOnlyList<StoredStudyGoal>> ListAsync(int userId, string? state, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ListAsync(connection, null, userId, state, token);
    }

    public async Task<StoredStudyGoal?> GetAsync(int userId, int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await GetAsync(connection, null, userId, id, token);
    }

    public Task<StudyGoalWrite> CreateAsync(int userId, StudyGoalData goal, string timeZone, DateTimeOffset now, CancellationToken token = default) =>
        InTransactionAsync((c, t) => CreateAsync(c, t, userId, goal, timeZone, now, token), token);

    public Task<StudyGoalWrite> UpdateAsync(int userId, int id, StudyGoalData goal, string timeZone, DateTimeOffset now,
        CancellationToken token = default) =>
        InTransactionAsync((c, t) => UpdateAsync(c, t, userId, id, goal, timeZone, now, token), token);

    public async Task<bool> DeleteAsync(int userId, int id, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await DeleteAsync(connection, null, userId, id, token);
    }

    public static Task<IReadOnlyList<StoredStudyGoal>> ListAsync(IDbConnection connection, IDbTransaction? transaction, int userId, string? state,
        CancellationToken token = default) => QueryAsync(connection, transaction, userId, null, state, token);

    public static async Task<StoredStudyGoal?> GetAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int id,
        CancellationToken token = default) => (await QueryAsync(connection, transaction, userId, id, null, token)).SingleOrDefault();

    /// <summary>The transaction has to be rolled back unless the result is Ok.</summary>
    public static async Task<StudyGoalWrite> CreateAsync(IDbConnection connection, IDbTransaction transaction, int userId, StudyGoalData goal,
        string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        const string insert = """
                              INSERT INTO "unshackled-word"."StudyGoals" ("UserId", "Name", "DueDate", "State")
                              VALUES
                                  (@UserId, @Name, DATE '0001-01-01' + @DueDay::int4, @State)
                              RETURNING "Id"
                              """;

        if (goal.BookIds.Count == 0) return new StudyGoalWrite(StudyGoalWriteStatus.NoBooks);

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(insert,
            new { UserId = userId, goal.Name, DueDay = goal.DueDate.DayNumber, goal.State }, transaction, cancellationToken: token));
        if (!await AddBooksAsync(connection, transaction, userId, id, goal.BookIds, timeZone, now, token))
        {
            return new StudyGoalWrite(StudyGoalWriteStatus.UnknownBook);
        }

        return new StudyGoalWrite(StudyGoalWriteStatus.Ok, await GetAsync(connection, transaction, userId, id, token));
    }

    /// <summary>The transaction has to be rolled back unless the result is Ok.</summary>
    public static async Task<StudyGoalWrite> UpdateAsync(IDbConnection connection, IDbTransaction transaction, int userId, int id,
        StudyGoalData goal, string timeZone, DateTimeOffset now, CancellationToken token = default)
    {
        const string lockGoal = """
                                SELECT g."Id"
                                FROM "unshackled-word"."StudyGoals" g
                                WHERE 1=1
                                    AND g."Id" = @Id
                                    AND g."UserId" = @UserId
                                FOR UPDATE
                                """;

        const string books = """
                             SELECT gr."ReadingId"
                                  , r."BookId"
                             FROM "unshackled-word"."StudyGoalReadings" gr
                                 JOIN "unshackled-word"."BookReadings" r ON r."Id" = gr."ReadingId"
                             WHERE 1=1
                                 AND gr."GoalId" = @Id
                             """;

        const string remove = """
                              DELETE FROM "unshackled-word"."StudyGoalReadings" gr
                              WHERE 1=1
                                  AND gr."GoalId" = @Id
                                  AND gr."ReadingId" = ANY(@Readings)
                              """;

        const string update = """
                              UPDATE "unshackled-word"."StudyGoals" g
                              SET "Name" = @Name
                                , "DueDate" = DATE '0001-01-01' + @DueDay::int4
                                , "State" = @State
                              WHERE 1=1
                                  AND g."Id" = @Id
                                  AND g."UserId" = @UserId
                              """;

        var locked = await connection.QuerySingleOrDefaultAsync<int?>(
            new CommandDefinition(lockGoal, new { Id = id, UserId = userId }, transaction, cancellationToken: token));
        if (locked is null) return new StudyGoalWrite(StudyGoalWriteStatus.NotFound);

        var before = (await GetAsync(connection, transaction, userId, id, token))!;
        var members = (await connection.QueryAsync<MemberBook>(
            new CommandDefinition(books, new { Id = id }, transaction, cancellationToken: token))).AsList();
        var had = members.Select(m => m.BookId).ToHashSet();
        var wanted = goal.BookIds.ToHashSet();

        if (before.State != ReadingStates.Open)
        {
            if (goal.Name != before.Name || goal.DueDate != before.DueDate || !wanted.SetEquals(had))
            {
                return new StudyGoalWrite(StudyGoalWriteStatus.Closed);
            }
        }
        // A goal whose readings were all deleted stays usable without a book.
        else if (wanted.Count == 0 && had.Count > 0)
        {
            return new StudyGoalWrite(StudyGoalWriteStatus.NoBooks);
        }

        await connection.ExecuteAsync(new CommandDefinition(update,
            new { Id = id, UserId = userId, goal.Name, DueDay = goal.DueDate.DayNumber, goal.State }, transaction, cancellationToken: token));

        var removed = members.Where(m => !wanted.Contains(m.BookId)).Select(m => m.ReadingId).ToArray();
        if (removed.Length > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(remove, new { Id = id, Readings = removed }, transaction, cancellationToken: token));
        }

        if (!await AddBooksAsync(connection, transaction, userId, id, wanted.Except(had), timeZone, now, token))
        {
            return new StudyGoalWrite(StudyGoalWriteStatus.UnknownBook);
        }

        return new StudyGoalWrite(StudyGoalWriteStatus.Ok, await GetAsync(connection, transaction, userId, id, token));
    }

    public static async Task<bool> DeleteAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int id,
        CancellationToken token = default)
    {
        // The memberships go with it (cascade), the readings stay.
        const string sql = """
                           DELETE FROM "unshackled-word"."StudyGoals" g
                           WHERE 1=1
                               AND g."Id" = @Id
                               AND g."UserId" = @UserId
                           """;

        return await connection.ExecuteAsync(new CommandDefinition(sql, new { Id = id, UserId = userId }, transaction, cancellationToken: token)) > 0;
    }

    private async Task<StudyGoalWrite> InTransactionAsync(Func<IDbConnection, IDbTransaction, Task<StudyGoalWrite>> write, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var result = await write(connection, transaction);
        if (result.Status == StudyGoalWriteStatus.Ok) transaction.Commit();

        return result;
    }

    /// <summary>Puts one reading per book into the goal; false if a book does not exist.</summary>
    private static async Task<bool> AddBooksAsync(IDbConnection connection, IDbTransaction transaction, int userId, int goalId,
        IEnumerable<int> bookIds, string timeZone, DateTimeOffset now, CancellationToken token)
    {
        // Keeps the reading from being deleted until the goal is stored; no row if that has just happened.
        const string keep = """
                            SELECT r."Id"
                            FROM "unshackled-word"."BookReadings" r
                            WHERE 1=1
                                AND r."Id" = @Id
                            FOR KEY SHARE
                            """;

        const string add = """
                           INSERT INTO "unshackled-word"."StudyGoalReadings" ("GoalId", "ReadingId")
                           VALUES
                               (@GoalId, @ReadingId)
                           """;

        // Before any reading is locked: a merge of books takes the table first and then the readings (LibraryRepository.Merge).
        await LibraryRepository.LockBooksTableAsync(connection, transaction, "ROW SHARE", token);

        // Always in the same order, so that two goals starting the same books wait for each other instead of deadlocking.
        foreach (var bookId in bookIds.Order())
        {
            int? kept = null;
            while (kept is null)
            {
                var found = await ReadingRepository.FindForBookAsync(connection, transaction, userId, bookId, token);
                var readingId = found is { State: ReadingStates.Open or ReadingStates.Finished } ? found.Id : (int?)null;
                if (readingId is null)
                {
                    var write = await ReadingRepository.CreateAsync(connection, transaction, userId,
                        new NewReading(bookId, null, null, null, ReadingStates.Open), timeZone, now, token);
                    if (write.Status == ReadingWriteStatus.UnknownBook) return false;

                    // OpenExists: another request started the book meanwhile (BookReadings_Open_UQ).
                    readingId = write.Reading?.Id ?? write.OpenId
                        ?? throw new InvalidOperationException($"No reading for book {bookId}: {write.Status}.");
                }

                kept = await connection.QuerySingleOrDefaultAsync<int?>(
                    new CommandDefinition(keep, new { Id = readingId }, transaction, cancellationToken: token));
            }

            await connection.ExecuteAsync(new CommandDefinition(add, new { GoalId = goalId, ReadingId = kept }, transaction, cancellationToken: token));
        }

        return true;
    }

    /// <summary>The goals, their memberships and the user's readings: a fixed number of queries however many goals there are.</summary>
    private static async Task<IReadOnlyList<StoredStudyGoal>> QueryAsync(IDbConnection connection, IDbTransaction? transaction, int userId, int? id,
        string? state, CancellationToken token)
    {
        const string sql = """
                           SELECT g."Id"
                                , g."Name"
                                , (g."DueDate" - DATE '0001-01-01')::int4 AS "DueDay"
                                , g."State"::text AS "State"
                                , g."CreatedAt"
                           FROM "unshackled-word"."StudyGoals" g
                           WHERE 1=1
                               AND g."UserId" = @UserId
                               AND (@Id::int4 IS NULL OR g."Id" = @Id)
                               AND (@State::text IS NULL OR g."State" = @State)
                           ORDER BY g."State" <> 'open'
                                  , CASE WHEN g."State" = 'open' THEN g."DueDate" END
                                  , g."CreatedAt" DESC
                                  , g."Id" DESC
                           """;

        const string memberships = """
                                   SELECT gr."GoalId"
                                        , gr."ReadingId"
                                   FROM "unshackled-word"."StudyGoalReadings" gr
                                   WHERE 1=1
                                       AND gr."GoalId" = ANY(@Ids)
                                   """;

        var rows = (await connection.QueryAsync<GoalRow>(
            new CommandDefinition(sql, new { UserId = userId, Id = id, State = state }, transaction, cancellationToken: token))).AsList();
        if (rows.Count == 0) return [];

        var members = (await connection.QueryAsync<Membership>(
                new CommandDefinition(memberships, new { Ids = rows.Select(r => r.Id).ToArray() }, transaction, cancellationToken: token)))
            .ToLookup(m => m.GoalId, m => m.ReadingId);
        var readings = (await ReadingRepository.ListAsync(connection, transaction, userId, null, token)).ToDictionary(r => r.Id);

        return rows.Select(r => new StoredStudyGoal(r.Id, r.Name, DateOnly.FromDayNumber(r.DueDay), r.State,
                new DateTimeOffset(DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc)),
                // A reading deleted between the queries is left out.
                members[r.Id].Where(readings.ContainsKey).Select(reading => readings[reading])
                    .OrderBy(reading => reading.Book.Title, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(reading => reading.Id)
                    .ToList()))
            .ToList();
    }

    private sealed record GoalRow
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public int DueDay { get; init; }
        public string State { get; init; } = string.Empty;
        public DateTime CreatedAt { get; init; }
    }

    private sealed record Membership
    {
        public int GoalId { get; init; }
        public int ReadingId { get; init; }
    }

    private sealed record MemberBook
    {
        public int ReadingId { get; init; }
        public int BookId { get; init; }
    }
}
