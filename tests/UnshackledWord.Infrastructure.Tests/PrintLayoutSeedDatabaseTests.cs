using System.Data;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Infrastructure.PrintLayouts;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.PrintLayouts;
using UnshackledWord.Infrastructure.Services;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0040.14 against a real Postgres (migration 0078): export and import of the printed editions. One rolled-back transaction per test;
/// an empty <c>Elb1871Words</c> gets a few made-up words inside it. Needs <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.
/// </summary>
[Collection("PrintLayoutDatabase")]
public class PrintLayoutSeedDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const string Isbn1 = "9783161484100";
    private const string Isbn2 = "9780306406157";

    private sealed record Ctx(IDbConnection C, IDbTransaction T, SeedLayout Layout, PrintLayoutSeedService Service, PrintBibleText Text,
        PrintLayoutCaller Maintainer, PrintLayoutCaller User)
    {
        private readonly AdminLogRepository _log = new(null!);

        public CancellationToken Ct => TestContext.Current.CancellationToken;

        public async Task<int> CreateAsync(string name = "Taschenausgabe", string[]? isbns = null, PrintLayoutCaller? caller = null, string state = "active") =>
            (await PrintLayoutRepository.CreateAsync(C, T, _log, caller ?? Maintainer,
                new PrintLayoutData(name, 1, 20, 2, 50, 22.5m, true, "continuous", true, false, (isbns ?? [Isbn1]).Order().ToList(), state), Ct)).Layout!.Id;

        /// <summary>The word that starts slot <paramref name="slot"/> in these tests.</summary>
        public int Index(int slot) => slot * 5;

        public PrintPageColumnRequest Column(int column, int index) => new() { Column = column, HebRefId = Text.HebRefId(index), Position = Text.Position(index) };

        public PrintPageBreakRequest Break(int index, int lines = 1) => new() { HebRefId = Text.HebRefId(index), Position = Text.Position(index), EmptyLinesBefore = lines };

        /// <summary>A page saved like in the editor.</summary>
        public async Task SaveAsync(int id, int page, int? lineCount = null, int shift = 0, params int[] breaks)
        {
            var slot = (page - 1) * 2;
            var content = new PrintPageContent
            {
                LineCount = lineCount,
                Columns = page == 1
                    ? [Column(1, 0), Column(2, Index(slot + 1) + shift)]
                    : [Column(1, Index(slot) + shift), Column(2, Index(slot + 1) + shift)],
                Breaks = breaks.Select(b => (PrintPageBreakRequest?)Break(b)).ToList(),
            };
            var write = await PrintLayoutRepository.ApplyPageAsync(C, T, id, page,
                (layout, recorded) => PrintPagePlanner.Save(Text, layout, recorded, page, content), Maintainer.UserId!.Value, PrintLayoutAuditSources.Edit, Ct);
            write.Refusal.ShouldBeNull(write.Refusal?.Problem?.Message);
        }

        public async Task ClearAsync(int id, int page)
        {
            var write = await PrintLayoutRepository.ApplyPageAsync(C, T, id, page, (layout, recorded) => PrintPagePlanner.Clear(Text, layout, recorded, page),
                Maintainer.UserId!.Value, PrintLayoutAuditSources.Edit, Ct);
            write.Changed.ShouldBeTrue();
        }

        public Task DeleteAsync(int id) => PrintLayoutRepository.DeleteAsync(C, T, _log, id, Maintainer, Ct);

        /// <summary>The word indexes of the paragraphs.</summary>
        public async Task<List<int>> BreaksAsync(int id) =>
            (await PrintLayoutRepository.GetBreaksAsync(C, T, id, Ct)).Select(b => Text.Find(b.HebRefId, b.Position).Index).ToList();

        public Task<SeedStepReport> ExportAsync() => Service.ExportAsync(C, T, Layout, null, Ct);

        public Task<SeedStepReport> ImportAsync(bool mirror = false) => Service.ImportAsync(C, T, Layout, mirror, null, Ct);

        public Task EmptyAsync() => C.ExecuteAsync("""DELETE FROM "unshackled-word"."PrintLayouts" """, null, T);

        public async Task<List<PrintLayout>> ListAsync() => (await PrintLayoutRepository.ListAsync(C, T, Maintainer, Ct)).ToList();

        public async Task<byte[]> FileAsync(string relative) => await File.ReadAllBytesAsync(Layout.Resolve(relative), Ct);

        public async Task EditFileAsync(string relative, Func<string, string> edit) =>
            await File.WriteAllTextAsync(Layout.Resolve(relative), edit(Encoding.UTF8.GetString(await FileAsync(relative))), SeedLayout.Utf8NoBom, Ct);

        /// <summary>The <c>columns</c> answer of an edition, without its database id.</summary>
        public async Task<string> ColumnsAnswerAsync(int id)
        {
            var layout = await PrintLayoutRepository.GetAsync(C, T, id, Ct);
            var columns = await PrintLayoutRepository.GetColumnsAsync(C, T, id, Ct);
            var breaks = await PrintLayoutRepository.GetBreaksAsync(C, T, id, Ct);
            var pages = await PrintLayoutRepository.GetPagesAsync(C, T, id, Ct);
            var words = await PrintBibleTextReader.ReadAsync(C, T, Ct);
            var repository = Substitute.For<IPrintLayoutRepository>();
            repository.GetAsync(id, Arg.Any<CancellationToken>()).Returns(layout);
            repository.GetColumnsAsync(id, Arg.Any<CancellationToken>()).Returns(columns);
            repository.GetBreaksAsync(id, Arg.Any<CancellationToken>()).Returns(breaks);
            repository.GetPagesAsync(id, Arg.Any<CancellationToken>()).Returns(pages);
            var reader = Substitute.For<IPrintBibleTextReader>();
            reader.ReadAsync(Arg.Any<CancellationToken>()).Returns(words);
            var outcome = await new PrintLayoutColumnsService(repository, reader, new PrintLayoutColumnsCache(TimeProvider.System)).GetAsync(id, Maintainer, Ct);
            var response = outcome.Answer!.Response;

            return JsonSerializer.Serialize(new { response.Columns, response.Breaks, response.LineCounts, response.Unplaced });
        }

        public async Task<int> CountAsync(string table) => await C.QuerySingleAsync<int>($"""SELECT count(*)::int4 FROM "unshackled-word"."{table}" """, null, T);
    }

    private static async Task WithTransactionAsync(Func<Ctx, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(Path.GetTempPath(), "print-seed-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);

            // The test sees only its own editions; everything is rolled back.
            await connection.ExecuteAsync("""DELETE FROM "unshackled-word"."PrintLayouts" """, null, transaction);
            await connection.ExecuteAsync("""
                INSERT INTO "unshackled-word"."Elb1871Words" ("BibleBookId", "Chapter", "Verse", "HebRefId", "PositionInVerse", "WordInContext")
                SELECT 1, 1, v, 1001000 + v, p, 'Wort' || (v * 100 + p)
                FROM generate_series(1, 30) v, generate_series(1, 10) p
                WHERE NOT EXISTS (SELECT 1 FROM "unshackled-word"."Elb1871Words")
                """, null, transaction);

            async Task<int> NewUserAsync() => await connection.QuerySingleAsync<int>("""
                INSERT INTO "unshackled-word"."Users" ("Email", "EmailNormalized", "DisplayName")
                VALUES (@Name || '@example.org', @Name || '@example.org', @Name)
                RETURNING "Id"
                """, new { Name = "print-seed-" + Guid.NewGuid().ToString("N") }, transaction);

            var fileService = new FileService();
            var settings = new DatabaseSeedSettings { SolutionAssetsPath = root, SolutionTempPath = root };
            var layout = new SeedLayout(fileService, settings, Path.Combine(root, "seed"));
            var service = new PrintLayoutSeedService(Substitute.For<IDbConnectionFactory>(), fileService, new SeedManifestStore(fileService),
                Options.Create(new AppSettings { DatabaseSeeding = settings }), NullLogger<PrintLayoutSeedService>.Instance);
            var text = PrintBibleText.Create(await PrintBibleTextReader.ReadAsync(connection, transaction, ct));

            await test(new Ctx(connection, transaction, layout, service, text, new PrintLayoutCaller(await NewUserAsync(), true),
                new PrintLayoutCaller(await NewUserAsync(), false)));

            await transaction.RollbackAsync(ct);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static readonly string[] Files = [SeedLayout.PrintLayoutEditionsPath, SeedLayout.PrintLayoutPagesPath, SeedLayout.PrintLayoutBreaksPath];

    /// <summary>Two editions with pages (one ends early, paragraphs, a next start on an unrecorded page) and one proposal of a user.</summary>
    private static async Task<(int First, int Second)> ArrangeAsync(Ctx x)
    {
        var first = await x.CreateAsync("Alpha, \"groß\"", [Isbn1, Isbn2]);
        var second = await x.CreateAsync("Beta", []);
        await x.SaveAsync(first, 1, breaks: [x.Index(1) + 2]);
        await x.SaveAsync(first, 2, lineCount: 31, breaks: [x.Index(2) + 1, x.Index(3) + 1]);
        await x.SaveAsync(first, 5);
        await x.SaveAsync(second, 3);
        await x.CreateAsync("Vorschlag", ["9791234567896"], x.User, "proposed");

        return (first, second);
    }

    [Fact]
    public Task ExportEmptyImport_ShouldGiveTheSameColumns_AndASecondImportChangesNothing() => WithTransactionAsync(async x =>
    {
        var (first, second) = await ArrangeAsync(x);
        var expected = (await x.ColumnsAnswerAsync(first), await x.ColumnsAnswerAsync(second));
        await x.ExportAsync();
        var bytes = await Task.WhenAll(Files.Select(x.FileAsync));
        await x.EmptyAsync();

        var report = await x.ImportAsync();

        report.Counts[PrintLayoutSeed.EditionsInserted].ShouldBe(2);
        report.Counts[PrintLayoutSeed.PagesInserted].ShouldBe(4);
        report.Counts[PrintLayoutSeed.Skipped].ShouldBe(0, string.Join('\n', report.Lists[PrintLayoutSeed.SkippedList].Items));
        report.Counts[PrintLayoutSeed.Conflicts].ShouldBe(0);
        var layouts = await x.ListAsync();
        layouts.Select(l => l.Data.Name).ShouldBe(["Alpha, \"groß\"", "Beta"]);
        layouts[0].Data.Isbns.ShouldBe([Isbn2, Isbn1]);
        layouts[0].RecordedPages.ShouldBe(3);
        layouts.ShouldAllBe(l => l.CreatedByUserId == null && l.Data.State == "active");
        (await x.ColumnsAnswerAsync(layouts[0].Id)).ShouldBe(expected.Item1);
        (await x.ColumnsAnswerAsync(layouts[1].Id)).ShouldBe(expected.Item2);
        (await x.C.QuerySingleAsync<int>("""SELECT count(*)::int4 FROM "unshackled-word"."PrintLayoutAudit" WHERE "PrintLayoutId" = ANY(@Ids) AND "Source" = 'import' AND "UserId" IS NULL""",
            new { Ids = layouts.Select(l => l.Id).ToArray() }, x.T)).ShouldBe(4);

        var again = await x.ImportAsync(mirror: true);

        again.Counts[PrintLayoutSeed.EditionsUnchanged].ShouldBe(2);
        again.Counts[PrintLayoutSeed.PagesUnchanged].ShouldBe(4);
        foreach (var name in new[] { "editionsInserted", "editionsUpdated", "editionsDeleted", "pagesInserted", "pagesUpdated", "pagesDeleted", "skipped", "conflicts" })
        {
            again.Counts[name].ShouldBe(0, name);
        }

        (await x.ListAsync()).Select(l => l.UpdatedAt).ShouldBe(layouts.Select(l => l.UpdatedAt));
        await x.ExportAsync();
        var after = await Task.WhenAll(Files.Select(x.FileAsync));
        for (var i = 0; i < Files.Length; i++) after[i].ShouldBe(bytes[i], Files[i]);
    });

    [Fact]
    public Task Export_ShouldHoldNoUserNoTimeAndNoProposedEdition_AndWriteTheManifest() => WithTransactionAsync(async x =>
    {
        await ArrangeAsync(x);

        var report = await x.ExportAsync();

        (report.Counts["editions"], report.Counts["pages"], report.Counts["breaks"]).ShouldBe((2, 4, 3));
        var all = string.Concat((await Task.WhenAll(Files.Select(x.FileAsync))).Select(Encoding.UTF8.GetString));
        all.ShouldNotContain("Vorschlag");
        all.ShouldNotContain("@example.org");
        all.ShouldNotContain("print-seed-");
        var manifest = await new SeedManifestStore(new FileService()).ReadAsync(x.Layout.ManifestPath, x.Ct);
        manifest!.PrintLayouts!.Rows.ShouldBe(9);
        manifest.PrintLayouts.Files.Select(f => f.Path).ShouldBe(Files);
        manifest.PrintLayouts.SeedVersion.ShouldBe(SeedVersion.Compute(manifest.PrintLayouts.Files));
    });

    [Fact]
    public Task Options_ShouldSurviveExportAndImport_AndBeOffInAnOlderFile() => WithTransactionAsync(async x =>
    {
        await x.EmptyAsync();
        var id = await x.CreateAsync();
        var data = (await x.ListAsync())[0].Data with
        {
            BookStart = "newRightPage", ChapterInMargin = true, IndentParagraphs = true, VersePerLineChapters = "19001-19150 20010-20029",
        };
        await x.C.ExecuteAsync("""
            UPDATE "unshackled-word"."PrintLayouts"
            SET "BookStart" = @BookStart, "ChapterInMargin" = true, "IndentParagraphs" = true, "VersePerLineChapters" = @VersePerLineChapters
            WHERE "Id" = @id
            """, new { id, data.BookStart, data.VersePerLineChapters }, x.T);
        await x.ExportAsync();
        await x.EmptyAsync();

        await x.ImportAsync();

        var stored = (await x.ListAsync())[0].Data;
        (stored with { Isbns = data.Isbns }).ShouldBe(data);
        (await x.ImportAsync()).Counts[PrintLayoutSeed.EditionsUnchanged].ShouldBe(1);

        // a file from before the options: three columns less
        await x.EditFileAsync(Files[0], text => string.Join('\n', text.Split('\n').Select(l =>
            l.Length == 0 ? l : string.Join(',', l.Split(',')[..^3]))));
        var older = await x.ImportAsync();

        older.Counts[PrintLayoutSeed.Skipped].ShouldBe(0);
        older.Counts[PrintLayoutSeed.EditionsUpdated].ShouldBe(1);
        stored = (await x.ListAsync())[0].Data;
        (stored.ChapterInMargin, stored.IndentParagraphs, stored.VersePerLineChapters).ShouldBe((false, false, ""));
    });

    [Fact]
    public Task Import_ShouldReplaceWhatAnImportWrote_AndKeepWhatWasChangedHere() => WithTransactionAsync(async x =>
    {
        var (first, _) = await ArrangeAsync(x);
        // the newer file: page 2 and 5 of Alpha moved
        await x.SaveAsync(first, 2, lineCount: 30, shift: 1, breaks: [x.Index(2) + 3]);
        await x.SaveAsync(first, 5, shift: 1);
        await x.ExportAsync();
        var newer = await Task.WhenAll(Files.Select(x.FileAsync));
        // the database: the older state, from an import
        await x.SaveAsync(first, 2, lineCount: 31, breaks: [x.Index(2) + 1, x.Index(3) + 1]);
        await x.SaveAsync(first, 5);
        await x.ExportAsync();
        await x.EmptyAsync();
        await x.ImportAsync();
        var id = (await x.ListAsync())[0].Id;
        // page 5 is changed here
        await x.SaveAsync(id, 5, shift: 2);
        for (var i = 0; i < Files.Length; i++) await File.WriteAllBytesAsync(x.Layout.Resolve(Files[i]), newer[i], x.Ct);

        var report = await x.ImportAsync(mirror: true);

        report.Counts[PrintLayoutSeed.PagesUpdated].ShouldBe(1);
        report.Counts[PrintLayoutSeed.Conflicts].ShouldBe(1);
        report.Lists[PrintLayoutSeed.ConflictList].Items.Single().ShouldContain("page 5");
        var pages = await PrintLayoutRepository.GetPagesAsync(x.C, x.T, id, x.Ct);
        pages.Single(p => p.Page == 2).LineCount.ShouldBe(30);
        var columns = await PrintLayoutRepository.GetColumnsAsync(x.C, x.T, id, x.Ct);
        columns.Single(c => c is { Page: 5, Column: 1 }).Position.ShouldBe(x.Text.Position(x.Index(8) + 2));
        var breaks = await PrintLayoutRepository.GetBreaksAsync(x.C, x.T, id, x.Ct);
        breaks.Count(b => b.HebRefId == x.Text.HebRefId(x.Index(3) + 1) && b.Position == x.Text.Position(x.Index(3) + 1)).ShouldBe(0);
        breaks.ShouldContain(b => b.HebRefId == x.Text.HebRefId(x.Index(2) + 3) && b.Position == x.Text.Position(x.Index(2) + 3));
    });

    [Fact]
    public Task Import_ShouldKeepTheSettings_WhenALocalPageHasMoreLines() => WithTransactionAsync(async x =>
    {
        await x.EmptyAsync();
        await x.CreateAsync();
        await x.ExportAsync();
        await x.EmptyAsync();
        await x.ImportAsync();
        var id = (await x.ListAsync())[0].Id;
        await x.SaveAsync(id, 4, lineCount: 45);
        await x.EditFileAsync(Files[0], text => text.Replace(",2,50,", ",2,40,", StringComparison.Ordinal));

        var report = await x.ImportAsync();

        report.Lists[PrintLayoutSeed.ConflictList].Items.Single().ShouldContain("would not fit");
        (await PrintLayoutRepository.GetAsync(x.C, x.T, id, x.Ct))!.Data.LinesPerColumn.ShouldBe(50);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Import_ShouldLeaveAClearedPageEmpty_UntilItIsRecordedAgain(bool mirror) => WithTransactionAsync(async x =>
    {
        await x.EmptyAsync();
        var source = await x.CreateAsync();
        foreach (var page in new[] { 1, 2, 3, 4 })
        {
            // a paragraph near the start and one on the last word of the page
            await x.SaveAsync(source, page, breaks: [x.Index((page - 1) * 2) + 1, x.Index(page * 2) - 1]);
        }

        await x.ExportAsync();
        await x.EmptyAsync();
        await x.ImportAsync();
        var id = (await x.ListAsync())[0].Id;
        await x.ClearAsync(id, 3);
        (await x.BreaksAsync(id)).ShouldBe([1, 9, 11, 19, 31, 39]);
        // a neighbour's paragraph at the border comes from the file again
        await x.C.ExecuteAsync("""DELETE FROM "unshackled-word"."PrintLayoutBreaks" WHERE "PrintLayoutId" = @id AND "HebRefId" = @HebRefId AND "Position" = @Position""",
            new { id, HebRefId = x.Text.HebRefId(19), Position = x.Text.Position(19) }, x.T);

        var report = await x.ImportAsync(mirror);
        var again = await x.ImportAsync(mirror);

        report.Lists[PrintLayoutSeed.RemovedHere].Items.Single().ShouldContain("page 3");
        report.Counts[PrintLayoutSeed.RemovedHere].ShouldBe(1);
        report.Counts[PrintLayoutSeed.Conflicts].ShouldBe(0);
        report.Counts[PrintLayoutSeed.PagesUpdated].ShouldBe(1);
        (again.Counts[PrintLayoutSeed.PagesInserted], again.Counts[PrintLayoutSeed.PagesUpdated], again.Counts[PrintLayoutSeed.PagesUnchanged]).ShouldBe((0, 0, 3));
        (await PrintLayoutRepository.GetPagesAsync(x.C, x.T, id, x.Ct)).Select(p => p.Page).ShouldBe([1, 2, 4]);
        (await PrintLayoutRepository.GetColumnsAsync(x.C, x.T, id, x.Ct)).ShouldNotContain(c => c.Page == 3);
        (await x.BreaksAsync(id)).ShouldBe([1, 9, 11, 19, 31, 39]);

        await x.SaveAsync(id, 3);

        (await x.CountAsync("PrintLayoutClearedPages")).ShouldBe(0);
        (await x.ImportAsync(mirror)).Counts[PrintLayoutSeed.RemovedHere].ShouldBe(0);
    });

    [Fact]
    public Task Import_ShouldNotCreateADeletedEditionAgain_ByKeyOrIsbn() => WithTransactionAsync(async x =>
    {
        await x.EmptyAsync();
        await x.CreateAsync("Mit ISBN", [Isbn1]);
        await x.CreateAsync("Ohne ISBN", []);
        await x.ExportAsync();
        foreach (var layout in await x.ListAsync()) await x.DeleteAsync(layout.Id);
        // the same print under another key
        await x.EditFileAsync(Files[0], text => string.Join('\n', text.Split('\n').Select(l => l.Contains(Isbn1) ? Guid.NewGuid().ToString("D") + l[36..] : l)));

        var report = await x.ImportAsync(mirror: true);

        report.Counts[PrintLayoutSeed.EditionsInserted].ShouldBe(0);
        report.Lists[PrintLayoutSeed.RemovedHere].Items.Count.ShouldBe(2);
        report.Lists[PrintLayoutSeed.RemovedHere].Items.ShouldAllBe(s => s.Contains("deleted here"));
        (await x.ListAsync()).ShouldBeEmpty();

        // created here again: the file's pages belong to it
        await x.CreateAsync("Mit ISBN", [Isbn1]);
        var back = await x.ImportAsync();

        back.Counts[PrintLayoutSeed.EditionsUnchanged].ShouldBe(1);
        back.Counts[PrintLayoutSeed.RemovedHere].ShouldBe(1);
    });

    [Fact]
    public Task DeletingASuggestedEdition_ShouldNotBeRemembered() => WithTransactionAsync(async x =>
    {
        var before = await x.CountAsync("PrintLayoutDeletedEditions");
        await x.DeleteAsync(await x.CreateAsync("Vorschlag", [Isbn2], x.User, "proposed"));

        (await x.CountAsync("PrintLayoutDeletedEditions")).ShouldBe(before);
    });

    [Fact]
    public Task Mirror_ShouldDeleteOnlyWhatTheFileLacks_AndNeverSuggestions() => WithTransactionAsync(async x =>
    {
        var (first, _) = await ArrangeAsync(x);
        await x.ExportAsync();
        var extra = await x.CreateAsync("Nur hier", []);
        var suggested = await x.CreateAsync("Mit Vorschlag", []);
        await x.C.ExecuteAsync("""INSERT INTO "unshackled-word"."PrintLayoutProposals" ("PrintLayoutId", "Page", "Desired", "UserId") VALUES (@suggested, 1, '{}', @user)""",
            new { suggested, user = x.User.UserId }, x.T);
        await x.SaveAsync(first, 7);

        var kept = await x.ImportAsync();

        kept.Counts[PrintLayoutSeed.EditionsDeleted].ShouldBe(0);
        kept.Counts[PrintLayoutSeed.PagesDeleted].ShouldBe(0);
        (await x.ListAsync()).Count.ShouldBe(5);

        var mirrored = await x.ImportAsync(mirror: true);

        mirrored.Counts[PrintLayoutSeed.EditionsDeleted].ShouldBe(1);
        mirrored.Counts[PrintLayoutSeed.PagesDeleted].ShouldBe(1);
        mirrored.Lists[PrintLayoutSeed.ConflictList].Items.Single().ShouldContain("suggestions");
        var ids = (await x.ListAsync()).Select(l => l.Id).ToList();
        ids.ShouldNotContain(extra);
        ids.ShouldContain(suggested);
        ids.Count.ShouldBe(4);
        (await PrintLayoutRepository.GetColumnsAsync(x.C, x.T, first, x.Ct)).ShouldNotContain(c => c.Page == 7);
        (await x.CountAsync("PrintLayoutProposals")).ShouldBeGreaterThanOrEqualTo(1);
    });

    [Fact]
    public Task Identity_ShouldFallBackToTheIsbn_AndRefuseClashes() => WithTransactionAsync(async x =>
    {
        await x.CreateAsync("A", [Isbn1]);
        await x.ExportAsync();
        await x.EmptyAsync();
        // the same edition, created here on its own: another key, same ISBN
        var here = await x.CreateAsync("A", [Isbn1]);

        var adopted = await x.ImportAsync();

        (adopted.Counts[PrintLayoutSeed.EditionsInserted], adopted.Counts[PrintLayoutSeed.EditionsUnchanged]).ShouldBe((0, 1));
        var key = await x.C.QuerySingleAsync<Guid>("""SELECT "SeedKey" FROM "unshackled-word"."PrintLayouts" WHERE "Id" = @here""", new { here }, x.T);
        Encoding.UTF8.GetString(await x.FileAsync(SeedLayout.PrintLayoutEditionsPath)).ShouldContain(key.ToString("D"));

        // a suggested edition of a user holds the ISBN: the file's edition is left out, the suggestion stays
        await x.EmptyAsync();
        await x.CreateAsync("Vorschlag", [Isbn1], x.User, "proposed");

        var refused = await x.ImportAsync(mirror: true);

        refused.Counts[PrintLayoutSeed.EditionsInserted].ShouldBe(0);
        refused.Counts[PrintLayoutSeed.Conflicts].ShouldBe(1);
        (await x.ListAsync()).Single().Data.Name.ShouldBe("Vorschlag");

        // the ISBNs of one line point to two editions here
        await x.EmptyAsync();
        await x.CreateAsync("Eins", [Isbn1]);
        await x.CreateAsync("Zwei", [Isbn2]);
        await x.EditFileAsync(SeedLayout.PrintLayoutEditionsPath, s => s.Replace(Isbn1, $"{Isbn2} {Isbn1}"));

        var both = await x.ImportAsync(mirror: true);

        both.Lists[PrintLayoutSeed.ConflictList].Items.Single().ShouldContain("several editions");
        (await x.ListAsync()).Count.ShouldBe(2);
    });

    [Fact]
    public Task BadEntries_ShouldBeSkippedAndNamed_AndTheRestImported() => WithTransactionAsync(async x =>
    {
        var (_, _) = await ArrangeAsync(x);
        await x.ExportAsync();
        await x.EditFileAsync(SeedLayout.PrintLayoutEditionsPath, s => s + $"{Guid.NewGuid():D},Kaputt,1,20,3,50,22.5,true,continuous,true,false,\nnot-a-key,Ohne,1\n");
        await x.EditFileAsync(SeedLayout.PrintLayoutPagesPath, s =>
        {
            var key = s.Split('\n')[1].Split(',')[0];
            return s + $"{key},99,,,,,,,\n{key},9,x,,,,,,\n{key},10,,9999999,1,Nie,,,\n{key},11,,{x.Text.HebRefId(0)},{x.Text.Position(0)},Rückwärts,,,\n{Guid.NewGuid():D},1,,,,,,,\n";
        });
        await x.EditFileAsync(SeedLayout.PrintLayoutBreaksPath, s => s + $"{s.Split('\n')[1].Split(',')[0]},{x.Text.HebRefId(1)},{x.Text.Position(1)},9,Wort\n");
        await x.EmptyAsync();

        var report = await x.ImportAsync();

        report.Counts[PrintLayoutSeed.EditionsInserted].ShouldBe(2);
        report.Counts[PrintLayoutSeed.PagesInserted].ShouldBe(4);
        var skipped = report.Lists[PrintLayoutSeed.SkippedList].Items;
        report.Counts[PrintLayoutSeed.Skipped].ShouldBe(8, string.Join('\n', skipped));
        skipped.ShouldContain(s => s.Contains("Kaputt"));
        skipped.ShouldContain(s => s.Contains("invalid key"));
        skipped.ShouldContain(s => s.Contains("page 99"));
        skipped.ShouldContain(s => s.Contains("unreadable line count"));
        skipped.ShouldContain(s => s.Contains("page 10"));
        skipped.ShouldContain(s => s.Contains("page 11"));
        skipped.ShouldContain(s => s.Contains("no such edition"));
        skipped.ShouldContain(s => s.Contains("empty lines"));
    });

    [Fact]
    public Task InitialApply_ShouldRunOnlyWithoutAnEdition() => WithTransactionAsync(async x =>
    {
        await x.CreateAsync();
        await x.ExportAsync();

        var skipped = await x.Service.ApplyInitialSeedAsync(x.C, x.T, x.Layout, x.Ct);
        await x.EmptyAsync();
        var applied = await x.Service.ApplyInitialSeedAsync(x.C, x.T, x.Layout, x.Ct);

        skipped.Reason.ShouldBe(SeedSkipReason.TablesNotEmpty);
        applied.Counts[PrintLayoutSeed.EditionsInserted].ShouldBe(1);
    });
}
