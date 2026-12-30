using System.Data;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Features.UserAdmin;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.ColorLayers;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.ColorLayers;
using UnshackledWord.Infrastructure.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0044.11 against a real Postgres with STEP words and the Elberfelder text (Genesis 1): seed and hiding of colour layers. Every test runs in one
/// rolled-back transaction on emptied colour tables. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c> or without that data.
/// </summary>
public class ColorLayerSeedDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const int Verse = 1001001;
    private const string Reason = "geheimer Grund";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed record Word(int Position, string Hash);

    private sealed class Context
    {
        public required IDbConnection Connection { get; init; }
        public required IDbTransaction Transaction { get; init; }
        public required int UserId { get; init; }
        public required string UserName { get; init; }
        public required List<Word> Hebrew { get; init; }
        public required List<Word> German { get; init; }

        public Task<int> Execute(string sql, object? parameters = null) => Connection.ExecuteAsync(sql, parameters, Transaction);

        public Task<ColorLayerSeedData> Export() => ColorLayerSeed.ReadAsync(Connection, Transaction, Token);

        public Task<SeedStepReport> Import(ColorLayerSeedData data) => ColorLayerSeed.ImportAsync(Connection, Transaction, data, Token);

        public async Task<IReadOnlyList<ColorLayerRecord>> Layers() => await ColorLayerRepository.ListAsync(Connection, Transaction, new ColorLayerViewer(null, true), null, Token);

        /// <summary>A layer with two styles, two reader tags and two rules, picked for the seed.</summary>
        public async Task<int> NewLayer(string name = "Ebene")
        {
            var layer = (await ColorLayerRepository.CreateLayerAsync(Connection, Transaction, UserId, name, "Zeile 1\r\nZeile 2", Token)).Id;
            // the same place in the legend: the id decides
            var first = await NewStyle(layer, "Rede", 5);
            var second = await NewStyle(layer, "Engel", 5);
            await NewSpan(layer, second, [0, 1], [new ColorSpanGermanRow { HebRefId = Verse, PositionInVerse = German[0].Position, Added = true, WordHash = German[0].Hash }]);
            await NewSpan(layer, first, [2], [new ColorSpanGermanRow { HebRefId = Verse, PositionInVerse = German[1].Position, Added = false, WordHash = German[1].Hash }]);
            await ColorBulkTagRepository.CreateAsync(Connection, Transaction, UserId, layer, new ColorBulkTagValues(second, 7, ["place", "person"], ["H4397H"], ["H4397G"], []),
                [new ColorExceptionRow { LxxRefId = Verse, Position = Hebrew[1].Position, WordHash = Hebrew[1].Hash }], Token);
            await ColorBulkTagRepository.CreateAsync(Connection, Transaction, UserId, layer, new ColorBulkTagValues(first, 7, [], ["H0430"], [], []), [], Token);
            (await ColorLayerRepository.SetInSeedAsync(Connection, Transaction, layer, true, Token)).Status.ShouldBe(ColorWriteStatus.Ok);

            return layer;
        }

        private async Task<int> NewStyle(int layer, string name, int order) => (await ColorLayerRepository.CreateStyleAsync(Connection, Transaction, UserId, layer,
            new ColorStyleValues(name, order, "yellow", null, "blue", true, "green", null, null, null, "red", true, false), Token)).Id;

        public async Task NewSpan(int layer, int style, int[] words, IReadOnlyList<ColorSpanGermanRow> german) =>
            (await ColorSpanRepository.CreateAsync(Connection, Transaction, UserId, layer, new ColorSpanValues(style, 1, 1,
                words.Select(i => new ColorSpanWordRow { LxxRefId = Verse, Position = Hebrew[i].Position, WordHash = Hebrew[i].Hash }).ToList(), german), Token))
            .Status.ShouldBe(ColorWriteStatus.Ok);

        public Task Empty() => Execute("""
            DELETE FROM "unshackled-word"."ColorLayers";
            DELETE FROM "unshackled-word"."ColorWordGroups";
            """);

        public Task<ColorWriteResult> Hide(int layer, bool hidden, string? reason) => ColorLayerRepository.SetHiddenAsync(Connection, Transaction,
            new AdminLogRepository(Substitute.For<IDbConnectionFactory>()), UserId, layer, hidden, reason, Token);
    }

    private static async Task WithDataAsync(Func<Context, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);

        var hebrew = (await connection.QueryAsync<(int Position, string Text)>("""
            SELECT DISTINCT ON ("PositionInVerse") "PositionInVerse", "Hebrew" FROM "unshackled-word"."StepHebrewWords" WHERE "LxxRefId" = @Verse
            ORDER BY "PositionInVerse", "Id"
            """, new { Verse }, transaction)).Select(w => new Word(w.Position, SourceKey.Hash(w.Text))).ToList();
        var german = (await connection.QueryAsync<(int Position, string Text)>("""
            SELECT "PositionInVerse", "WordInContext" FROM "unshackled-word"."Elb1871Words" WHERE "HebRefId" = @Verse ORDER BY "PositionInVerse"
            """, new { Verse }, transaction)).Select(w => new Word(w.Position, SourceKey.Hash(w.Text))).ToList();
        Assert.SkipWhen(hebrew.Count < 3 || german.Count < 3, "The database has no STEP words or no Elberfelder text.");

        var name = "color-seed-" + Guid.NewGuid().ToString("N");
        var userId = await connection.QuerySingleAsync<int>("""
            INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
            VALUES (@name || '@example.org', @name || '@example.org', @name)
            RETURNING "Id"
            """, new { name }, transaction);
        var context = new Context { Connection = connection, Transaction = transaction, UserId = userId, UserName = name, Hebrew = hebrew, German = german };
        await context.Empty();

        await test(context);

        await transaction.RollbackAsync(Token);
    }

    private static string Text(ColorLayerSeedData data) => string.Concat(
        new[]
        {
            ColorLayerSeedFiles.Serialize(data.Layers).Bytes, ColorLayerSeedFiles.Serialize(data.Styles).Bytes,
            ColorLayerSeedFiles.Serialize(data.Spans).Bytes, ColorLayerSeedFiles.Serialize(data.BulkTags).Bytes,
        }.Select(Encoding.UTF8.GetString));

    [Fact]
    public async Task Export_empty_tables_import_gives_the_same_layer_without_creator_and_a_second_import_changes_nothing() => await WithDataAsync(async context =>
    {
        await context.NewLayer();
        await context.NewLayer("Zweite");
        var exported = await context.Export();
        exported.Styles.Take(2).Select(s => (s.Style, s.Name)).ShouldBe([(1, "Rede"), (2, "Engel")]);
        exported.Spans.Take(2).Select(s => s.Style).ShouldBe([2, 1]);
        exported.BulkTags.Take(2).Select(s => (s.Style, s.Classes)).ShouldBe([(2, "person place"), (1, "")]);

        await context.Empty();
        var first = await context.Import(exported);
        var layers = await context.Layers();
        var second = await context.Import(exported);

        first.Counts.ShouldBe(new Dictionary<string, int> { ["inserted"] = 2, ["updated"] = 0, ["unchanged"] = 0, ["conflicts"] = 0, ["skipped"] = 0 });
        second.Counts["unchanged"].ShouldBe(2);
        layers.ShouldAllBe(l => l.CreatorUserId == null && l.InSeed && l.HiddenAt == null && l.SpanCount == 2 && l.BulkTagCount == 2);
        (await context.Layers()).Select(l => (l.Id, l.UpdatedAt)).ShouldBe(layers.Select(l => (l.Id, l.UpdatedAt)));
        Text(await context.Export()).ShouldBe(Text(exported));
    });

    [Fact]
    public async Task A_rule_with_a_word_group_comes_back_in_an_empty_installation() => await WithDataAsync(async context =>
    {
        var layer = await context.NewLayer();
        var group = await ColorGroupRepository.CreateAsync(context.Connection, context.Transaction, context.UserId, "Flüche", "Text", ["H0779", "H7045"], Token);
        var style = (await context.Connection.QueryAsync<int>("""SELECT "Id" FROM "unshackled-word"."ColorStyles" WHERE "LayerId" = @layer ORDER BY "Id" """,
            new { layer }, context.Transaction)).First();
        await ColorBulkTagRepository.CreateAsync(context.Connection, context.Transaction, context.UserId, layer,
            new ColorBulkTagValues(style, 9, [], [], ["H7045"], [group]), [], Token);
        var exported = await context.Export();

        await context.Empty();
        (await context.Import(exported)).Counts["groups"].ShouldBe(1);

        var rule = (await ColorBulkTagRepository.ListAsync(context.Connection, context.Transaction, (await context.Layers()).Single().Id, Token)).Last();
        rule.Definition.Keys.ShouldBe(["H0779", "H7045"], ignoreOrder: true);
        rule.ExcludedKeys.ShouldBe(["H7045"]);
        var again = await context.Export();
        Text(again).ShouldBe(Text(exported));
        ColorLayerSeedFiles.Serialize(again.Groups).Sha256.ShouldBe(ColorLayerSeedFiles.Serialize(exported.Groups).Sha256);
        (await context.Import(exported)).Counts["unchanged"].ShouldBe(1);
    });

    [Fact]
    public async Task The_written_files_hold_no_user_no_time_and_nothing_of_a_hidden_or_unpicked_layer() => await WithDataAsync(async context =>
    {
        var picked = await context.NewLayer();
        await context.Hide(picked, true, Reason);
        await context.Hide(picked, false, null);
        await context.Hide(await context.NewLayer("Versteckt"), true, Reason);
        await ColorLayerRepository.SetInSeedAsync(context.Connection, context.Transaction, await context.NewLayer("Privat"), false, Token);

        var directory = Directory.CreateTempSubdirectory("color-seed-").FullName;
        try
        {
            var files = new FileService();
            var service = new ColorLayerSeedService(Substitute.For<IDbConnectionFactory>(), files, new SeedManifestStore(files), Options.Create(new AppSettings()),
                NullLogger<ColorLayerSeedService>.Instance);
            var layout = new SeedLayout(files, new DatabaseSeedSettings(), directory);

            var report = await service.ExportAsync(context.Connection, context.Transaction, layout, null, Token);

            report.Counts.ShouldBe(new Dictionary<string, int> { ["layers"] = 1, ["styles"] = 2, ["spans"] = 2, ["bulkTags"] = 2 });
            var written = Directory.GetFiles(Path.Combine(directory, "color-layers"));
            written.Select(Path.GetFileName).Order().ShouldBe(["bulk-tags.csv", "groups.csv", "layers.csv", "spans.csv", "styles.csv"]);
            var text = string.Concat(written.Select(File.ReadAllText));
            foreach (var secret in new[] { context.UserName, "@", Reason, "Versteckt", "Privat", DateTime.UtcNow.Year + "-" })
            {
                text.ShouldNotContain(secret);
            }

            // whole lines, so that nothing can hide between the known values
            var key = await context.Connection.ExecuteScalarAsync<string>("""SELECT "SeedKey"::text FROM "unshackled-word"."ColorLayers" WHERE "Id" = @picked""", new { picked }, context.Transaction);
            (await File.ReadAllTextAsync(Path.Combine(directory, "color-layers", "layers.csv"), Token)).ShouldBe($"SeedKey,Name,Description\n{key},Ebene,\"Zeile 1\nZeile 2\"\n");
            File.ReadAllLines(Path.Combine(directory, "color-layers", "styles.csv"))[1].ShouldBe($"{key},1,Rede,yellow,,blue,True,green,,,,red,True,False");
            var (h, g) = (context.Hebrew, context.German);
            File.ReadAllLines(Path.Combine(directory, "color-layers", "spans.csv"))[1]
                .ShouldBe($"{key},2,1,1,{Verse}.{h[0].Position}.0.{h[0].Hash} {Verse}.{h[1].Position}.0.{h[1].Hash},+{Verse}.{g[0].Position}.{g[0].Hash}");
            File.ReadAllLines(Path.Combine(directory, "color-layers", "bulk-tags.csv"))[1]
                .ShouldBe($"{key},2,person place,H4397H,H4397G,{Verse}.{h[1].Position}.0.{h[1].Hash},");

            (await service.ReadFilesAsync(layout, Token))!.Layers.Count.ShouldBe(1);
            File.Delete(Path.Combine(directory, "color-layers", "styles.csv"));
            await Should.ThrowAsync<InvalidDataException>(() => service.ReadFilesAsync(layout, Token));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    });

    [Fact]
    public async Task A_layer_with_a_local_creator_is_not_overwritten_but_listed() => await WithDataAsync(async context =>
    {
        var layer = await context.NewLayer();
        var exported = await context.Export();
        await ColorLayerRepository.UpdateLayerAsync(context.Connection, context.Transaction, context.UserId, layer, "Hier geändert", null, Token);
        var before = Text(await context.Export());

        var report = await context.Import(exported);

        report.Counts["conflicts"].ShouldBe(1);
        report.Lists["conflictLayers"].Items.ShouldBe(["Ebene"]);
        Text(await context.Export()).ShouldBe(before);
        (await context.Layers()).Single().CreatorUserId.ShouldBe(context.UserId);
    });

    [Fact]
    public async Task An_imported_layer_is_replaced_as_a_whole_keeps_its_id_and_what_maintainers_decided_and_others_stay() => await WithDataAsync(async context =>
    {
        await context.NewLayer();
        var exported = await context.Export();
        await context.Empty();
        await context.Import(exported);
        var imported = (await context.Layers()).Single();
        await context.Hide(imported.Id, true, Reason);
        await ColorLayerRepository.SetInSeedAsync(context.Connection, context.Transaction, imported.Id, false, Token);
        var own = await context.NewLayer("Eigene");

        exported.Layers[0].Name = "Neuer Name";
        var changed = exported with { Spans = [exported.Spans[1]], BulkTags = [] };
        var report = await context.Import(changed);

        report.Counts["updated"].ShouldBe(1);
        var layers = await context.Layers();
        layers.Count.ShouldBe(2);
        layers.Single(l => l.Id == own).SpanCount.ShouldBe(2);
        var after = layers.Single(l => l.Id == imported.Id);
        (after.Name, after.SpanCount, after.BulkTagCount, after.InSeed, after.HiddenReason).ShouldBe(("Neuer Name", 1, 0, false, Reason));
        after.UpdatedAt.ShouldBeGreaterThan(imported.UpdatedAt);
        (await context.Import(changed)).Counts["unchanged"].ShouldBe(1);
    });

    [Fact]
    public async Task Words_that_changed_are_skipped_and_listed_and_a_tag_without_words_is_left_out() => await WithDataAsync(async context =>
    {
        await context.NewLayer();
        var exported = await context.Export();
        await context.Empty();
        exported.Spans[0].Words = exported.Spans[0].Words.Replace(context.Hebrew[0].Hash, "00000000");
        exported.Spans[0].German = exported.Spans[0].German.Replace(context.German[0].Hash, "00000000");
        exported.Spans[1].Words = exported.Spans[1].Words.Replace(context.Hebrew[2].Hash, "00000000");
        exported.BulkTags[0].Exceptions = exported.BulkTags[0].Exceptions.Replace(context.Hebrew[1].Hash, "00000000");

        var report = await context.Import(exported);

        report.Counts["skipped"].ShouldBe(5);
        report.Lists["skippedRows"].Items.ShouldContain(i => i.Contains("no word of this tag is left"));
        var stored = await context.Export();
        var span = stored.Spans.ShouldHaveSingleItem();
        (span.Words, span.German).ShouldBe(($"{Verse}.{context.Hebrew[1].Position}.0.{context.Hebrew[1].Hash}", ""));
        stored.BulkTags[0].Exceptions.ShouldBe("");
        (await context.Import(exported)).Counts["unchanged"].ShouldBe(1);
    });

    [Fact]
    public async Task Hiding_and_showing_a_layer_is_logged_once_with_its_reason() => await WithDataAsync(async context =>
    {
        var layer = await context.NewLayer();

        (await context.Hide(layer, true, Reason)).Status.ShouldBe(ColorWriteStatus.Ok);
        await context.Hide(layer, true, Reason);
        (await context.Layers()).Single().HiddenReason.ShouldBe(Reason);
        await context.Hide(layer, false, null);
        await context.Hide(layer, false, null);
        (await context.Hide(-1, true, Reason)).Status.ShouldBe(ColorWriteStatus.NotFound);
        (await ColorLayerRepository.SetInSeedAsync(context.Connection, context.Transaction, -1, true, Token)).Status.ShouldBe(ColorWriteStatus.NotFound);

        var shown = (await context.Layers()).Single();
        (shown.HiddenAt, shown.HiddenReason).ShouldBe((null, null));
        var log = (await context.Connection.QueryAsync<(string Action, int? Target, string Details)>("""
            SELECT "Action", "TargetUserId", "Details"::text FROM "unshackled-word"."AdminLog" WHERE "ActorUserId" = @UserId ORDER BY "Id"
            """, new { context.UserId }, context.Transaction)).ToList();
        log.Select(l => (l.Action, l.Target)).ShouldBe([(AdminLogActions.ColorLayerHidden, context.UserId), (AdminLogActions.ColorLayerUnhidden, context.UserId)]);
        JsonDocument.Parse(log[0].Details).RootElement.GetProperty("reason").GetString().ShouldBe(Reason);
    });
}
