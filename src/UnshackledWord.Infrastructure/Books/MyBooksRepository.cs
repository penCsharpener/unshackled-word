using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;

namespace UnshackledWord.Infrastructure.Books;

/// <summary>
/// Dapper access for the file of a user's own data (roadmap 0047.17 and 0047.18). Every statement is bound to the given user, and the number of
/// statements does not depend on the size of the file. The static methods run on a given transaction, so the database tests can roll back.
/// </summary>
public sealed class MyBooksRepository : IMyBooksRepository
{
    private readonly IDbConnectionFactory _factory;

    public MyBooksRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<MyBooksStored> ExportAsync(int userId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        // one moment, so that every book of a reading and every reading of a goal is in the file
        using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);

        return await ExportAsync(connection, transaction, userId, token);
    }

    public async Task<MyBooksImportResult> ImportAsync(int userId, MyBooksData data, bool preview, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var result = await ImportAsync(connection, transaction, userId, data, preview, token);

        // without a commit the transaction is rolled back
        if (!preview && result.Refusal is null) transaction.Commit();

        return result;
    }

    public static async Task<MyBooksStored> ExportAsync(IDbConnection connection, IDbTransaction transaction, int userId,
        CancellationToken token = default)
    {
        var readings = await ReadingRepository.ListAsync(connection, transaction, userId, null, token);
        var goals = await StudyGoalRepository.ListAsync(connection, transaction, userId, null, token);
        var notes = await BookNoteRepository.ListAllAsync(connection, transaction, userId, token);
        var books = await LibraryRepository.ExportBooksByIdAsync(connection, transaction,
            readings.Select(r => r.Book.Id).Concat(notes.Select(n => n.BookId)).Distinct().ToArray(), token);

        return new MyBooksStored(books, readings, goals, notes);
    }

    /// <summary>
    /// Lock order as elsewhere: the table <c>LibraryBooks</c> first (EXCLUSIVE, as the import of the library), then rows of readings. Under that lock
    /// nobody starts a reading, writes a new note or fills a goal, so nothing decided here changes before the commit. The transaction has to be
    /// rolled back after a refusal.
    /// </summary>
    public static async Task<MyBooksImportResult> ImportAsync(IDbConnection connection, IDbTransaction transaction, int userId, MyBooksData data,
        bool preview, CancellationToken token = default)
    {
        if (!preview) await LibraryRepository.LockBooksTableAsync(connection, transaction, "EXCLUSIVE", token);

        var notes = await ExistingNotesAsync(connection, transaction, userId, data.Notes, token);

        // a book only a note refers to that is here already is not added again
        var referenced = data.Readings.Select(r => r.Book).Concat(data.Notes.Where(n => !notes.ContainsKey(n.Id)).Select(n => n.Book)).ToHashSet();
        var plan = await LibraryRepository.PlanBooksAsync(connection, transaction, data.Books.Where(b => referenced.Contains(b.Position)).ToList(),
            token);
        if (plan.NewBooks.Count > MyBooksLimits.MaxNewBooks)
        {
            return new MyBooksImportResult(LibraryErrorCodes.TooManyNewBooks, [], 0, 0, Nothing);
        }

        var targets = plan.Books.ToDictionary(m => m.Book.Position, m => m.Match.Kind switch
        {
            LibraryMatchKind.New => -m.Book.Position,
            LibraryMatchKind.TwiceInFile => -m.Match.EarlierPosition!.Value,
            _ => m.Match.BookId!.Value,
        });

        var (readBooks, goalReadings) = await ExistingReadingsAsync(connection, transaction, userId, preview, token);
        var existing = new MyBooksExisting(targets, readBooks, goalReadings,
            await ExistingGoalsAsync(connection, transaction, userId, token), notes,
            await NoteCountsAsync(connection, transaction, userId, targets.Values.Where(id => id > 0).Distinct().ToArray(), token));
        var decisions = MyBooksPlanner.Decide(data, existing);
        var titles = plan.NewBooks.Select(b => b.Title).ToList();
        if (preview) return new MyBooksImportResult(null, titles, plan.NewAuthors, plan.NewPublishers, decisions);

        var added = await LibraryRepository.AddBooksAsync(connection, transaction, plan, userId, token);
        int BookId(int target) => target > 0 ? target : added.ByPosition[-target];

        var readingIds = await AddReadingsAsync(connection, transaction, userId, decisions.Readings, BookId, token);
        await AddGoalsAsync(connection, transaction, userId, decisions.Goals, readingIds, token);
        await AddNotesAsync(connection, transaction, userId, decisions.Notes, BookId, token);

        return new MyBooksImportResult(null, titles, added.AuthorIds.Count, added.PublisherIds.Count, decisions);
    }

    private static MyBooksDecisions Nothing => new([], [], [], [], []);

    private static async Task<Dictionary<Guid, string>> ExistingNotesAsync(IDbConnection connection, IDbTransaction transaction, int userId,
        IReadOnlyList<FileNote> notes, CancellationToken token)
    {
        const string sql = """
                           SELECT n."Id"
                                , n."BodyMarkdown"
                           FROM "unshackled-word"."BookNotes" n
                           WHERE 1=1
                               AND n."UserId" = @UserId
                               AND n."Id" = ANY(@Ids)
                           """;

        var rows = await connection.QueryAsync<(Guid Id, string BodyMarkdown)>(new CommandDefinition(sql,
            new { UserId = userId, Ids = notes.Select(n => n.Id).Distinct().ToArray() }, transaction, cancellationToken: token));

        return rows.ToDictionary(r => r.Id, r => r.BodyMarkdown);
    }

    /// <summary>The books the user has read in, and per book the reading a new goal would take (as <see cref="StudyGoalRepository"/> does).</summary>
    private static async Task<(HashSet<int> Books, Dictionary<int, int> ForGoals)> ExistingReadingsAsync(IDbConnection connection,
        IDbTransaction transaction, int userId, bool preview, CancellationToken token)
    {
        const string sql = """
                           SELECT r."Id"
                                , r."BookId"
                                , r."State"::text AS "State"
                           FROM "unshackled-word"."BookReadings" r
                           WHERE 1=1
                               AND r."UserId" = @UserId
                           ORDER BY r."State" <> 'open'
                                  , r."ClosedOn" DESC
                                  , r."Id" DESC
                           """;

        // the lock keeps a reading a new goal takes from being deleted until the goal is stored
        var rows = (await connection.QueryAsync<(int Id, int BookId, string State)>(new CommandDefinition(preview ? sql : sql + "\nFOR KEY SHARE",
            new { UserId = userId }, transaction, cancellationToken: token))).AsList();

        var latest = rows.DistinctBy(r => r.BookId).ToList();

        return (latest.Select(r => r.BookId).ToHashSet(),
            latest.Where(r => r.State is ReadingStates.Open or ReadingStates.Finished).ToDictionary(r => r.BookId, r => r.Id));
    }

    private static async Task<IReadOnlyList<(string Name, DateOnly DueDate)>> ExistingGoalsAsync(IDbConnection connection,
        IDbTransaction transaction, int userId, CancellationToken token)
    {
        const string sql = """
                           SELECT g."Name"
                                , (g."DueDate" - DATE '0001-01-01')::int4 AS "DueDay"
                           FROM "unshackled-word"."StudyGoals" g
                           WHERE 1=1
                               AND g."UserId" = @UserId
                           """;

        var rows = await connection.QueryAsync<(string Name, int DueDay)>(
            new CommandDefinition(sql, new { UserId = userId }, transaction, cancellationToken: token));

        return rows.Select(r => (r.Name, DateOnly.FromDayNumber(r.DueDay))).ToList();
    }

    private static async Task<Dictionary<int, int>> NoteCountsAsync(IDbConnection connection, IDbTransaction transaction, int userId, int[] bookIds,
        CancellationToken token)
    {
        const string sql = """
                           SELECT n."BookId"
                                , count(*)::int4 AS "Notes"
                           FROM "unshackled-word"."BookNotes" n
                           WHERE 1=1
                               AND n."UserId" = @UserId
                               AND n."BookId" = ANY(@BookIds)
                           GROUP BY n."BookId"
                           """;

        var rows = await connection.QueryAsync<(int BookId, int Notes)>(
            new CommandDefinition(sql, new { UserId = userId, BookIds = bookIds }, transaction, cancellationToken: token));

        return rows.ToDictionary(r => r.BookId, r => r.Notes);
    }

    /// <summary>Adds the readings with their entries, in the order of the file; returns the id per key.</summary>
    private static async Task<Dictionary<int, int>> AddReadingsAsync(IDbConnection connection, IDbTransaction transaction, int userId,
        IReadOnlyList<(FileReading Reading, int Book)> readings, Func<int, int> bookId, CancellationToken token)
    {
        const string nextIds = """
                               SELECT nextval(pg_get_serial_sequence('"unshackled-word"."BookReadings"', 'Id'))::int4
                               FROM generate_series(1, @Count)
                               """;

        const string insertReadings = """
                                      INSERT INTO "unshackled-word"."BookReadings"
                                          ("Id", "UserId", "BookId", "FromPage", "ToPage", "DueDate", "State", "ClosedOn", "CreatedAt")
                                      OVERRIDING SYSTEM VALUE
                                      SELECT u."Id", @UserId, u."BookId", u."FromPage", u."ToPage", DATE '0001-01-01' + u."DueDay", u."State"
                                           , DATE '0001-01-01' + u."ClosedDay", u."CreatedAt"
                                      FROM unnest(@Ids, @BookIds, @FromPages, @ToPages, @DueDays, @States, @ClosedDays, @CreatedAts)
                                          AS u("Id", "BookId", "FromPage", "ToPage", "DueDay", "State", "ClosedDay", "CreatedAt")
                                      """;

        const string insertEntries = """
                                     INSERT INTO "unshackled-word"."BookReadingEntries" ("ReadingId", "ReadOn", "FromPage", "ToPage", "CreatedAt")
                                     SELECT u."ReadingId", DATE '0001-01-01' + u."ReadDay", u."FromPage", u."ToPage", u."CreatedAt"
                                     FROM unnest(@ReadingIds, @ReadDays, @FromPages, @ToPages, @CreatedAts)
                                         WITH ORDINALITY AS u("ReadingId", "ReadDay", "FromPage", "ToPage", "CreatedAt", "Position")
                                     ORDER BY u."Position"
                                     """;

        if (readings.Count == 0) return [];

        var ids = (await connection.QueryAsync<int>(new CommandDefinition(nextIds, new { readings.Count }, transaction, cancellationToken: token)))
            .Order().ToArray();

        await connection.ExecuteAsync(new CommandDefinition(insertReadings, new
        {
            Ids = ids,
            UserId = userId,
            BookIds = readings.Select(r => bookId(r.Book)).ToArray(),
            FromPages = readings.Select(r => r.Reading.Pages.From).ToArray(),
            ToPages = readings.Select(r => r.Reading.Pages.To).ToArray(),
            DueDays = readings.Select(r => r.Reading.DueDate?.DayNumber).ToArray(),
            States = readings.Select(r => r.Reading.State).ToArray(),
            ClosedDays = readings.Select(r => r.Reading.ClosedOn?.DayNumber).ToArray(),
            CreatedAts = readings.Select(r => r.Reading.CreatedAt.UtcDateTime).ToArray(),
        }, transaction, cancellationToken: token));

        var now = DateTime.UtcNow;
        var entries = readings.SelectMany((r, i) => r.Reading.Entries.Select(e => (ReadingId: ids[i], Entry: e,
            CreatedAt: EntryTime(r.Reading.CreatedAt.UtcDateTime, e.ReadOn, now)))).ToList();
        if (entries.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(insertEntries, new
            {
                ReadingIds = entries.Select(e => e.ReadingId).ToArray(),
                ReadDays = entries.Select(e => e.Entry.ReadOn?.DayNumber).ToArray(),
                FromPages = entries.Select(e => e.Entry.Pages.From).ToArray(),
                ToPages = entries.Select(e => e.Entry.Pages.To).ToArray(),
                CreatedAts = entries.Select(e => e.CreatedAt).ToArray(),
            }, transaction, cancellationToken: token));
        }

        return readings.Select((r, i) => (r.Reading.Key, Id: ids[i])).ToDictionary(x => x.Key, x => x.Id);
    }

    /// <summary>
    /// The file has no time of an entry. The list of open readings is ordered by the newest one, so it gets the day it was read on, and not the
    /// moment of the import.
    /// </summary>
    private static DateTime EntryTime(DateTime reading, DateOnly? readOn, DateTime now)
    {
        var day = readOn?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var time = day > reading ? day.Value : reading;

        return time > now ? now : time;
    }

    private static async Task AddGoalsAsync(IDbConnection connection, IDbTransaction transaction, int userId, IReadOnlyList<AddedGoal> goals,
        IReadOnlyDictionary<int, int> readingIds, CancellationToken token)
    {
        const string nextIds = """
                               SELECT nextval(pg_get_serial_sequence('"unshackled-word"."StudyGoals"', 'Id'))::int4
                               FROM generate_series(1, @Count)
                               """;

        const string insertGoals = """
                                   INSERT INTO "unshackled-word"."StudyGoals" ("Id", "UserId", "Name", "DueDate", "State", "CreatedAt")
                                   OVERRIDING SYSTEM VALUE
                                   SELECT u."Id", @UserId, u."Name", DATE '0001-01-01' + u."DueDay", u."State", u."CreatedAt"
                                   FROM unnest(@Ids, @Names, @DueDays, @States, @CreatedAts) AS u("Id", "Name", "DueDay", "State", "CreatedAt")
                                   """;

        const string insertMembers = """
                                     INSERT INTO "unshackled-word"."StudyGoalReadings" ("GoalId", "ReadingId")
                                     SELECT u."GoalId", u."ReadingId"
                                     FROM unnest(@GoalIds, @ReadingIds) AS u("GoalId", "ReadingId")
                                     """;

        if (goals.Count == 0) return;

        var ids = (await connection.QueryAsync<int>(new CommandDefinition(nextIds, new { goals.Count }, transaction, cancellationToken: token)))
            .Order().ToArray();

        await connection.ExecuteAsync(new CommandDefinition(insertGoals, new
        {
            Ids = ids,
            UserId = userId,
            Names = goals.Select(g => g.Goal.Name).ToArray(),
            DueDays = goals.Select(g => g.Goal.DueDate.DayNumber).ToArray(),
            States = goals.Select(g => g.Goal.State).ToArray(),
            CreatedAts = goals.Select(g => g.Goal.CreatedAt.UtcDateTime).ToArray(),
        }, transaction, cancellationToken: token));

        var members = goals.SelectMany((g, i) => g.Members.Select(m => (GoalId: ids[i], ReadingId: m.ReadingId ?? readingIds[m.Key!.Value])))
            .ToList();
        if (members.Count == 0) return;

        await connection.ExecuteAsync(new CommandDefinition(insertMembers, new
        {
            GoalIds = members.Select(m => m.GoalId).ToArray(),
            ReadingIds = members.Select(m => m.ReadingId).ToArray(),
        }, transaction, cancellationToken: token));
    }

    private static async Task AddNotesAsync(IDbConnection connection, IDbTransaction transaction, int userId,
        IReadOnlyList<(FileNote Note, int Book)> notes, Func<int, int> bookId, CancellationToken token)
    {
        const string sql = """
                           INSERT INTO "unshackled-word"."BookNotes"
                               ("Id", "UserId", "BookId", "FromPage", "ToPage", "Line", "BodyMarkdown", "CreatedAt", "UpdatedAt")
                           SELECT u."Id", @UserId, u."BookId", u."FromPage", u."ToPage", u."Line"::int2, u."BodyMarkdown", u."CreatedAt", u."UpdatedAt"
                           FROM unnest(@Ids, @BookIds, @FromPages, @ToPages, @Lines, @Bodies, @CreatedAts, @UpdatedAts)
                               AS u("Id", "BookId", "FromPage", "ToPage", "Line", "BodyMarkdown", "CreatedAt", "UpdatedAt")
                           """;

        if (notes.Count == 0) return;

        await connection.ExecuteAsync(new CommandDefinition(sql, new
        {
            Ids = notes.Select(n => n.Note.Id).ToArray(),
            UserId = userId,
            BookIds = notes.Select(n => bookId(n.Book)).ToArray(),
            FromPages = notes.Select(n => n.Note.Data.FromPage).ToArray(),
            ToPages = notes.Select(n => n.Note.Data.ToPage).ToArray(),
            Lines = notes.Select(n => n.Note.Data.Line).ToArray(),
            Bodies = notes.Select(n => n.Note.Data.BodyMarkdown).ToArray(),
            CreatedAts = notes.Select(n => n.Note.CreatedAt.UtcDateTime).ToArray(),
            UpdatedAts = notes.Select(n => n.Note.UpdatedAt.UtcDateTime).ToArray(),
        }, transaction, cancellationToken: token));
    }
}
