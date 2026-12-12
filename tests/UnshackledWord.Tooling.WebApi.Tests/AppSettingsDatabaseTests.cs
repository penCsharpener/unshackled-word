using Dapper;
using UnshackledWord.Application.Features.RuntimeSettings;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.RuntimeSettings;
using Db = UnshackledWord.Tooling.WebApi.Tests.UserAdminDatabaseTests;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Admin setting AgentMaxTokensPerRun (migration 0066): set, reset and the admin log row of each change (real Postgres).</summary>
public class AppSettingsDatabaseTests
{
    [Fact]
    public async Task SetAndReset_StoreTheValue_AndLogEveryChange()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Db.ConnectionString), $"{Db.EnvVar} is not set.");
        var factory = new Db.TestFactory(Db.ConnectionString!);
        var actor = await Db.CreateUserAsync(factory, ["user", "admin"]);
        var repository = new AppSettingsRepository(factory, new AdminLogRepository(factory));
        var caps = new AgentRunCaps(repository);
        var token = TestContext.Current.CancellationToken;
        var before = await repository.GetAsync(AppSettingKeys.AgentMaxTokensPerRun, token);

        try
        {
            await repository.SetAsync(AppSettingKeys.AgentMaxTokensPerRun, AgentTokenCap.Format(1_000_000_000), actor, token);
            (await caps.OverrideAsync(token)).ShouldBe(1_000_000_000);
            (await repository.GetAsync(AppSettingKeys.AgentMaxTokensPerRun, token))!.UpdatedByUserId.ShouldBe(actor);

            await repository.SetAsync(AppSettingKeys.AgentMaxTokensPerRun, null, actor, token);
            (await caps.OverrideAsync(token)).ShouldBeNull();

            using var connection = await factory.CreateDbConnectionAsync(token);
            var details = (await connection.QueryAsync<string>(
                """SELECT "Details"::text FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @actor AND "Action" = @action ORDER BY "Id" """,
                new { actor, action = AdminLogActions.AppSettingChanged })).ToList();
            details.Count.ShouldBe(2);
            details[0].ShouldContain("\"newValue\": \"1000000000\"");
            details[1].ShouldContain("\"oldValue\": \"1000000000\"");
        }
        finally
        {
            await repository.SetAsync(AppSettingKeys.AgentMaxTokensPerRun, before?.Value, actor, CancellationToken.None);
        }
    }
}
