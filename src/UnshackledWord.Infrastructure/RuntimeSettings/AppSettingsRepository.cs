using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.UserAdmin;

namespace UnshackledWord.Infrastructure.RuntimeSettings;

/// <summary>Table <c>AppSettings</c> (migration 0066); every change is logged as <c>app_setting_changed</c> with key, old and new value.</summary>
public sealed class AppSettingsRepository : IAppSettingsRepository
{
    private const string SelectOne = """
        SELECT s."Key"
             , s."Value"
             , s."UpdatedAt"
             , s."UpdatedByUserId"
        FROM "unshackled-word"."AppSettings" s
        WHERE s."Key" = @Key
        """;

    private const string SelectValueForUpdate = """
        SELECT s."Value"
        FROM "unshackled-word"."AppSettings" s
        WHERE s."Key" = @Key
        FOR UPDATE
        """;

    private const string Upsert = """
        INSERT INTO "unshackled-word"."AppSettings" ("Key", "Value", "UpdatedAt", "UpdatedByUserId")
        VALUES (@Key, @Value, now(), @ActorUserId)
        ON CONFLICT ("Key") DO UPDATE
            SET "Value" = EXCLUDED."Value"
              , "UpdatedAt" = EXCLUDED."UpdatedAt"
              , "UpdatedByUserId" = EXCLUDED."UpdatedByUserId"
        """;

    private const string Delete = """
        DELETE FROM "unshackled-word"."AppSettings"
        WHERE "Key" = @Key
        """;

    private readonly IDbConnectionFactory _factory;
    private readonly IAdminLogRepository _adminLog;

    public AppSettingsRepository(IDbConnectionFactory factory, IAdminLogRepository adminLog)
    {
        _factory = factory;
        _adminLog = adminLog;
    }

    public async Task<AppSettingRecord?> GetAsync(string key, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await connection.QuerySingleOrDefaultAsync<AppSettingRecord>(new CommandDefinition(SelectOne, new { Key = key }, cancellationToken: token));
    }

    public async Task SetAsync(string key, string? value, int actorUserId, CancellationToken token = default)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var old = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(SelectValueForUpdate, new { Key = key }, transaction, cancellationToken: token));

        if (value is null)
        {
            await connection.ExecuteAsync(new CommandDefinition(Delete, new { Key = key }, transaction, cancellationToken: token));
        }
        else
        {
            await connection.ExecuteAsync(new CommandDefinition(Upsert, new { Key = key, Value = value, ActorUserId = actorUserId }, transaction, cancellationToken: token));
        }

        var details = JsonSerializer.Serialize(new { key, oldValue = old, newValue = value });
        await _adminLog.AppendAsync(new AdminLogEntry(actorUserId, AdminLogActions.AppSettingChanged, null, null, details), transaction, token);
        transaction.Commit();
    }
}
