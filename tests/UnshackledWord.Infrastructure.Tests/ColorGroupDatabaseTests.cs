using System.Data;
using Dapper;
using Npgsql;
using Shouldly;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Infrastructure.ColorLayers;
using Xunit;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>Word groups against a migrated database (roadmap 0045.1); every test rolls back.</summary>
public sealed class ColorGroupDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, int, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        using var transaction = connection.BeginTransaction();

        var userId = await connection.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = "group-" + Guid.NewGuid().ToString("N") }, transaction);

        await test(connection, transaction, userId);

        transaction.Rollback();
    }

    [Fact]
    public Task A_write_replaces_name_and_keys() => WithTransactionAsync(async (c, t, userId) =>
    {
        var id = await ColorGroupRepository.CreateAsync(c, t, userId, "Flüche", null, ["H0779", "H7045"], Token);

        var status = await ColorGroupRepository.UpdateAsync(c, t, id, "Sünden", "Text", ["G0266"], Token);

        status.ShouldBe(ColorWriteStatus.Ok);
        var group = (await ColorGroupRepository.GetAsync(c, t, id, Token)).ShouldNotBeNull();
        group.Name.ShouldBe("Sünden");
        group.Description.ShouldBe("Text");
        group.Keys.ShouldBe(["G0266"]);
        group.KeyCount.ShouldBe(1);
        group.RuleCount.ShouldBe(0);
    });

    [Fact]
    public Task A_missing_group_is_not_found() => WithTransactionAsync(async (c, t, _) =>
    {
        (await ColorGroupRepository.GetAsync(c, t, -1, Token)).ShouldBeNull();
        (await ColorGroupRepository.UpdateAsync(c, t, -1, "x", null, [], Token)).ShouldBe(ColorWriteStatus.NotFound);
        (await ColorGroupRepository.DeleteAsync(c, t, -1, Token)).ShouldBe(ColorWriteStatus.NotFound);
    });

    [Fact]
    public Task A_group_a_rule_uses_stays() => WithTransactionAsync(async (c, t, userId) =>
    {
        var id = await ColorGroupRepository.CreateAsync(c, t, userId, "Tugenden", null, ["G0026"], Token);
        var ruleId = await c.QuerySingleAsync<int>("""
            WITH layer AS (
                INSERT INTO "unshackled-word"."ColorLayers" ("SeedKey", "Name", "CreatorUserId", "Cc0ConfirmedAt")
                VALUES (gen_random_uuid(), 'Ebene', @UserId, now())
                RETURNING "Id"
            ), style AS (
                INSERT INTO "unshackled-word"."ColorStyles" ("LayerId", "Name", "SortOrder", "Bold")
                SELECT "Id", 'Stil', 1, true FROM layer
                RETURNING "Id", "LayerId"
            )
            INSERT INTO "unshackled-word"."ColorBulkTags" ("LayerId", "StyleId", "SortOrder")
            SELECT "LayerId", "Id", 1 FROM style
            RETURNING "Id"
            """, new { UserId = userId }, t);
        await c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."ColorBulkTagGroups" ("BulkTagId", "GroupId")
            VALUES (@RuleId, @GroupId)
            """, new { RuleId = ruleId, GroupId = id }, t);
        var layerId = await c.QuerySingleAsync<int>("""SELECT "LayerId" FROM "unshackled-word"."ColorBulkTags" WHERE "Id" = @RuleId""",
            new { RuleId = ruleId }, t);
        var rule = (await ColorBulkTagRepository.ListAsync(c, t, layerId, Token)).Single();
        rule.GroupIds.ShouldBe([id]);
        rule.Definition.Keys.ShouldBe(["G0026"]);

        (await ColorGroupRepository.DeleteAsync(c, t, id, Token)).ShouldBe(ColorWriteStatus.InUse);

        await c.ExecuteAsync("""DELETE FROM "unshackled-word"."ColorBulkTags" WHERE "Id" = @RuleId""", new { RuleId = ruleId }, t);
        (await ColorGroupRepository.DeleteAsync(c, t, id, Token)).ShouldBe(ColorWriteStatus.Ok);
    });
}
