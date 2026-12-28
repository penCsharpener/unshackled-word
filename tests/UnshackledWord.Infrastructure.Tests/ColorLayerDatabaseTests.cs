using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Infrastructure.ColorLayers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0044.3: migration 0088 and the SQL of <see cref="ColorLayerRepository"/> against a real Postgres. Every test runs in one transaction that is rolled back
/// and uses its own new users. Point <c>UNSHACKLEDWORD_TEST_POSTGRES</c> at a migrated test database (never the dev database itself), otherwise the tests are skipped.
/// </summary>
public class ColorLayerDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        using var transaction = connection.BeginTransaction();

        await test(connection, transaction);

        transaction.Rollback();
    }

    private static Task<int> NewUserAsync(IDbConnection c, IDbTransaction t) =>
        c.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
            RETURNING "Id"
            """, new { Name = "color-" + Guid.NewGuid().ToString("N") }, t);

    private static ColorStyleValues Style(string name = "Engel", int? sortOrder = null, string? background = "yellow") =>
        new(name, sortOrder, background, null, null, false, "green", null, null, null, null, false, false);

    private static async Task<int> NewLayerAsync(IDbConnection c, IDbTransaction t, int userId) =>
        (await ColorLayerRepository.CreateLayerAsync(c, t, userId, "Ebene", null, Token)).Id;

    private static async Task<int> NewStyleAsync(IDbConnection c, IDbTransaction t, int userId, int layerId, ColorStyleValues? style = null) =>
        (await ColorLayerRepository.CreateStyleAsync(c, t, userId, layerId, style ?? Style(), Token)).Id;

    /// <summary>One reader tag with a word and a correction, and one rule with a key and an exception.</summary>
    private static Task AddTagsAsync(IDbConnection c, IDbTransaction t, int layerId, int styleId) =>
        c.ExecuteAsync("""
            WITH span AS (
                INSERT INTO "unshackled-word"."ColorSpans" ("LayerId", "StyleId", "BibleBookId", "Chapter")
                VALUES (@LayerId, @StyleId, 1, 1)
                RETURNING "Id"
            ), word AS (
                INSERT INTO "unshackled-word"."ColorSpanWords" ("SpanId", "LxxRefId", "Position", "Occurrence", "WordHash")
                SELECT "Id", 1001002, 1, 0, '00000000' FROM span
            ), german AS (
                INSERT INTO "unshackled-word"."ColorSpanGerman" ("SpanId", "HebRefId", "PositionInVerse", "Added", "WordHash")
                SELECT "Id", 1001002, 1, true, '00000000' FROM span
            ), rule AS (
                INSERT INTO "unshackled-word"."ColorBulkTags" ("LayerId", "StyleId", "WordClasses", "SortOrder")
                VALUES (@LayerId, @StyleId, '{person,ordinal}', 0)
                RETURNING "Id"
            ), rule_key AS (
                INSERT INTO "unshackled-word"."ColorBulkTagKeys" ("BulkTagId", "StrongsKey")
                SELECT "Id", 'H4397H' FROM rule
            )
            INSERT INTO "unshackled-word"."ColorBulkTagExceptions" ("BulkTagId", "LxxRefId", "Position", "Occurrence", "WordHash")
            SELECT "Id", 1001002, 1, 0, '00000000' FROM rule
            """, new { LayerId = layerId, StyleId = styleId }, t);

    [Fact]
    public async Task A_layer_with_two_styles_is_read_back_in_legend_order_with_its_marks() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, user);
        var first = await NewStyleAsync(c, t, user, layer);
        var second = await NewStyleAsync(c, t, user, layer, new ColorStyleValues("Rede", null, null, "red", "blue", true, null, "teal", "pink", "grey", "brown", true, true));

        var styles = await ColorLayerRepository.ListStylesAsync(c, t, [layer], Token);

        styles.Select(s => (s.Id, s.SortOrder)).ShouldBe([(first, 0), (second, 1)]);
        styles[0].Background.ShouldBe("yellow");
        styles[0].Underline.ShouldBe("green");
        var rede = styles[1];
        (rede.Brackets, rede.Quotes, rede.QuotesDouble, rede.DottedUnderline, rede.Box, rede.Circle, rede.MarginLine, rede.Bold, rede.Italic)
            .ShouldBe(("red", "blue", true, "teal", "pink", "grey", "brown", true, true));
        rede.Background.ShouldBeNull();
    });

    [Fact]
    public async Task Another_user_changes_nothing_and_an_imported_layer_refuses_its_former_creator() => await WithTransactionAsync(async (c, t) =>
    {
        var creator = await NewUserAsync(c, t);
        var other = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, creator);
        var style = await NewStyleAsync(c, t, creator, layer);

        async Task AllRefusedAsync(int userId)
        {
            ColorWriteResult[] results =
            [
                await ColorLayerRepository.UpdateLayerAsync(c, t, userId, layer, "Neu", null, Token),
                await ColorLayerRepository.CreateStyleAsync(c, t, userId, layer, Style(), Token),
                await ColorLayerRepository.UpdateStyleAsync(c, t, userId, layer, style, Style("Neu"), Token),
                await ColorLayerRepository.DeleteStyleAsync(c, t, userId, layer, style, null, true, Token),
                await ColorLayerRepository.DeleteLayerAsync(c, t, userId, layer, Token),
            ];
            results.ShouldAllBe(r => r.Status == ColorWriteStatus.Forbidden);
        }

        await AllRefusedAsync(other);
        await c.ExecuteAsync("""UPDATE "unshackled-word"."ColorLayers" SET "CreatorUserId" = NULL WHERE "Id" = @Id""", new { Id = layer }, t);
        await AllRefusedAsync(creator);

        (await ColorLayerRepository.ListAsync(c, t, new ColorLayerViewer(null, false), layer, Token)).Single().Name.ShouldBe("Ebene");
        (await ColorLayerRepository.ListStylesAsync(c, t, [layer], Token)).Single().Name.ShouldBe("Engel");
    });

    [Fact]
    public async Task A_hidden_layer_is_seen_only_by_its_creator_and_maintainers() => await WithTransactionAsync(async (c, t) =>
    {
        var creator = await NewUserAsync(c, t);
        var other = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, creator);
        await c.ExecuteAsync("""UPDATE "unshackled-word"."ColorLayers" SET "HiddenAt" = now() WHERE "Id" = @Id""", new { Id = layer }, t);

        async Task<bool> SeesAsync(int? userId, bool maintainer) =>
            (await ColorLayerRepository.ListAsync(c, t, new ColorLayerViewer(userId, maintainer), layer, Token)).Count == 1;

        (await SeesAsync(null, false)).ShouldBeFalse();
        (await SeesAsync(other, false)).ShouldBeFalse();
        (await SeesAsync(creator, false)).ShouldBeTrue();
        (await SeesAsync(other, true)).ShouldBeTrue();
    });

    [Fact]
    public async Task Deleting_a_style_in_use_is_refused_then_moves_or_deletes_its_tags() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, user);
        var foreignStyle = await NewStyleAsync(c, t, user, await NewLayerAsync(c, t, user));
        var used = await NewStyleAsync(c, t, user, layer);
        var target = await NewStyleAsync(c, t, user, layer, Style("Ziel"));
        await AddTagsAsync(c, t, layer, used);

        var refused = await ColorLayerRepository.DeleteStyleAsync(c, t, user, layer, used, null, false, Token);
        refused.ShouldBe(new ColorWriteResult(ColorWriteStatus.InUse, Usage: new ColorStyleUsage(1, 1)));
        (await ColorLayerRepository.DeleteStyleAsync(c, t, user, layer, used, foreignStyle, false, Token)).Status.ShouldBe(ColorWriteStatus.BadMoveTarget);
        (await ColorLayerRepository.DeleteStyleAsync(c, t, user, layer, foreignStyle, null, true, Token)).Status.ShouldBe(ColorWriteStatus.NotFound);

        (await ColorLayerRepository.DeleteStyleAsync(c, t, user, layer, used, target, false, Token)).Status.ShouldBe(ColorWriteStatus.Ok);
        var moved = (await ColorLayerRepository.ListStylesAsync(c, t, [layer], Token)).Single();
        (moved.Id, moved.SpanCount, moved.BulkTagCount).ShouldBe((target, 1, 1));

        (await ColorLayerRepository.DeleteStyleAsync(c, t, user, layer, target, null, true, Token)).Status.ShouldBe(ColorWriteStatus.Ok);
        var left = (await ColorLayerRepository.ListAsync(c, t, new ColorLayerViewer(user, false), layer, Token)).Single();
        (left.SpanCount, left.BulkTagCount).ShouldBe((0, 0));
    });

    [Fact]
    public async Task Deleting_a_layer_takes_styles_tags_and_rules_with_it() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, user);
        await AddTagsAsync(c, t, layer, await NewStyleAsync(c, t, user, layer));

        (await ColorLayerRepository.DeleteLayerAsync(c, t, user, layer, Token)).Status.ShouldBe(ColorWriteStatus.Ok);

        // The style foreign keys of tags and rules have no cascade: they are checked when the layer's cascades are through.
        await c.ExecuteAsync("SET CONSTRAINTS ALL IMMEDIATE", transaction: t);
        (await c.ExecuteScalarAsync<int>("""
            SELECT (SELECT count(*) FROM "unshackled-word"."ColorStyles" WHERE "LayerId" = @Id)
                 + (SELECT count(*) FROM "unshackled-word"."ColorSpans" WHERE "LayerId" = @Id)
                 + (SELECT count(*) FROM "unshackled-word"."ColorBulkTags" WHERE "LayerId" = @Id)
            """, new { Id = layer }, t)).ShouldBe(0);
    });

    [Fact]
    public async Task The_limits_hold_for_layers_and_styles() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var layer = 0;
        for (var i = 0; i < ColorLayerLimits.LayersPerUser; i++)
        {
            layer = await NewLayerAsync(c, t, user);
        }

        for (var i = 0; i < ColorLayerLimits.StylesPerLayer; i++)
        {
            await NewStyleAsync(c, t, user, layer);
        }

        (await ColorLayerRepository.CreateLayerAsync(c, t, user, "Zu viel", null, Token)).Status.ShouldBe(ColorWriteStatus.LimitReached);
        (await ColorLayerRepository.CreateStyleAsync(c, t, user, layer, Style(), Token)).Status.ShouldBe(ColorWriteStatus.LimitReached);
    });

    [Fact]
    public async Task Every_write_below_a_layer_sets_its_time() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, user);

        async Task ShouldTouchAsync(Func<Task<ColorWriteResult>> write)
        {
            await c.ExecuteAsync("""UPDATE "unshackled-word"."ColorLayers" SET "UpdatedAt" = '2000-01-01Z' WHERE "Id" = @Id""", new { Id = layer }, t);
            (await write()).Status.ShouldBe(ColorWriteStatus.Ok);
            (await ColorLayerRepository.ListAsync(c, t, new ColorLayerViewer(user, false), layer, Token)).Single().UpdatedAt.Year.ShouldBeGreaterThan(2000);
        }

        var style = 0;
        await ShouldTouchAsync(async () =>
        {
            var result = await ColorLayerRepository.CreateStyleAsync(c, t, user, layer, Style(sortOrder: 4), Token);
            style = result.Id;
            return result;
        });
        await ShouldTouchAsync(() => ColorLayerRepository.UpdateStyleAsync(c, t, user, layer, style, Style("Neu"), Token));
        (await ColorLayerRepository.ListStylesAsync(c, t, [layer], Token)).Single().SortOrder.ShouldBe(4);
        await ShouldTouchAsync(() => ColorLayerRepository.DeleteStyleAsync(c, t, user, layer, style, null, false, Token));
        await ShouldTouchAsync(() => ColorLayerRepository.UpdateLayerAsync(c, t, user, layer, "Neu", null, Token));
    });

    [Fact]
    public async Task The_database_knows_the_same_colours_as_the_code() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, user);
        foreach (var color in ColorNames.All)
        {
            await NewStyleAsync(c, t, user, layer, new ColorStyleValues(color, null, color, color, color, false, color, color, color, color, color, false, false));
        }

        (await ColorLayerRepository.ListStylesAsync(c, t, [layer], Token)).Count.ShouldBe(ColorNames.All.Length);
    });

    [Theory]
    [InlineData("violet")]
    [InlineData(null)]
    public async Task The_database_refuses_an_unknown_colour_and_a_style_without_a_mark(string? background) => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, user);

        (await Should.ThrowAsync<PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."ColorStyles" ("LayerId", "Name", "SortOrder", "Background")
            VALUES (@LayerId, 'x', 0, @Background)
            """, new { LayerId = layer, Background = background }, t))).SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    });

    [Fact]
    public async Task A_reader_tag_is_written_read_changed_and_deleted_only_by_the_creator_with_a_style_of_the_layer() => await WithTransactionAsync(async (c, t) =>
    {
        var user = await NewUserAsync(c, t);
        var other = await NewUserAsync(c, t);
        var layer = await NewLayerAsync(c, t, user);
        var style = await NewStyleAsync(c, t, user, layer);
        var second = await NewStyleAsync(c, t, user, layer, Style("Zwei"));
        var foreignStyle = await NewStyleAsync(c, t, user, await NewLayerAsync(c, t, user));
        var values = new ColorSpanValues(style, 1, 1,
            [new ColorSpanWordRow { LxxRefId = 1001002, Position = 1, Occurrence = 1, WordHash = "0000000a" }],
            [new ColorSpanGermanRow { HebRefId = 1001002, PositionInVerse = 2, Added = false, WordHash = "0000000b" }]);

        (await ColorSpanRepository.CreateAsync(c, t, other, layer, values, Token)).Status.ShouldBe(ColorWriteStatus.Forbidden);
        (await ColorSpanRepository.CreateAsync(c, t, user, layer, values with { StyleId = foreignStyle }, Token)).Status.ShouldBe(ColorWriteStatus.NotFound);
        var id = (await ColorSpanRepository.CreateAsync(c, t, user, layer, values, Token)).Id;

        var span = (await ColorSpanRepository.ListAsync(c, t, layer, 1, 1, Token)).Single();
        (span.Id, span.StyleId).ShouldBe((id, style));
        span.Words.Select(w => (w.LxxRefId, w.Position, w.Occurrence, w.WordHash)).ShouldBe([(1001002, 1, (short)1, "0000000a")]);
        span.German.Select(g => (g.HebRefId, g.PositionInVerse, g.Added, g.WordHash)).ShouldBe([(1001002, 2, false, "0000000b")]);
        (await ColorSpanRepository.ListAsync(c, t, layer, 1, 2, Token)).ShouldBeEmpty();

        (await ColorSpanRepository.UpdateAsync(c, t, other, layer, id, second, null, Token)).Status.ShouldBe(ColorWriteStatus.Forbidden);
        (await ColorSpanRepository.UpdateAsync(c, t, user, layer, id, second, null, Token)).Status.ShouldBe(ColorWriteStatus.Ok);
        var restyled = (await ColorSpanRepository.ListAsync(c, t, layer, 1, 1, Token)).Single();
        (restyled.StyleId, restyled.Words.Count, restyled.German.Count).ShouldBe((second, 1, 1));
        (await ColorSpanRepository.UpdateAsync(c, t, user, layer, id, second, values with { German = [] }, Token)).Status.ShouldBe(ColorWriteStatus.Ok);
        (await ColorSpanRepository.ListAsync(c, t, layer, 1, 1, Token)).Single().German.ShouldBeEmpty();

        (await ColorSpanRepository.DeleteAsync(c, t, other, layer, id, Token)).Status.ShouldBe(ColorWriteStatus.Forbidden);
        (await ColorSpanRepository.DeleteAsync(c, t, user, layer, id, Token)).Status.ShouldBe(ColorWriteStatus.Ok);
        (await ColorSpanRepository.DeleteAsync(c, t, user, layer, id, Token)).Status.ShouldBe(ColorWriteStatus.NotFound);
    });
}
