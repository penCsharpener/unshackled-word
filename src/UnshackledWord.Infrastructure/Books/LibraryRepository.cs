using System.Data;
using System.Text.Json;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.Books;

/// <summary>
/// Dapper access to the shared library (roadmap 0047.2, migration 0092). The instance methods open a connection and a transaction; the static ones run on a
/// given connection and transaction so the database tests can roll back.
/// </summary>
public sealed partial class LibraryRepository : ILibraryRepository
{
    private const string AuthorNameIndex = "LibraryAuthors_Name_UQ";
    private const string PublisherNameIndex = "LibraryPublishers_Name_UQ";
    private const string IsbnKey = "LibraryBookIsbns_PK";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IDbConnectionFactory _factory;
    private readonly IAdminLogRepository _adminLog;

    public LibraryRepository(IDbConnectionFactory factory, IAdminLogRepository adminLog)
    {
        _factory = factory;
        _adminLog = adminLog;
    }

    /// <summary>
    /// One transaction. A unique or foreign key violation means another request got in between the check and the write: the transaction is rolled back
    /// and <paramref name="onViolation"/> turns it into the answer the check would have given, or null to let it fail.
    /// </summary>
    private async Task<LibraryWrite<T>> WriteAsync<T>(Func<IDbConnection, IDbTransaction, Task<LibraryWrite<T>>> write,
        Func<IDbConnection, PostgresException, Task<LibraryWrite<T>?>> onViolation, CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        try
        {
            using var transaction = connection.BeginTransaction();
            var result = await write(connection, transaction);
            if (result.Status == LibraryWriteStatus.Ok) transaction.Commit();

            return result;
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation)
        {
            if (await onViolation(connection, ex) is { } answer) return answer;

            throw;
        }
    }

    private static async Task LogAsync<T>(IAdminLogRepository adminLog, IDbTransaction transaction, LibraryCaller caller, string action, string entity,
        int id, int createdByUserId, T before, T? after, CancellationToken token)
        where T : class
    {
        if (!LibraryRules.IsLogged(caller, createdByUserId)) return;

        var details = JsonSerializer.Serialize(new { entity, id, before, after }, Json);
        await adminLog.AppendAsync(new AdminLogEntry(caller.UserId, action, createdByUserId, DetailsJson: details), transaction, token);
    }

    /// <summary>Escapes LIKE wildcards (backslash is Postgres' default escape character) and wraps the text for a "contains" search.</summary>
    private static string? Contains(string? query) =>
        query is null ? null : "%" + query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
