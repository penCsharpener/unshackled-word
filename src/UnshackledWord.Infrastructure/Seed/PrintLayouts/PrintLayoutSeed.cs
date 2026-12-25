using System.Data;
using System.Globalization;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Infrastructure.PrintLayouts;

namespace UnshackledWord.Infrastructure.Seed.PrintLayouts;

/// <summary>
/// Reads and applies the seed of the printed editions (roadmap 0040.14). Every method runs on a given connection and transaction, so the
/// database tests can roll back; <see cref="PrintLayoutSeedService"/> adds the files.
/// <para>
/// Identity: <c>PrintLayouts.SeedKey</c>. A file edition whose key is unknown here is the local edition that holds one of its ISBNs (which then
/// takes over the key); an edition without ISBNs is only known by its key. ISBNs pointing to several local editions, to one that another line
/// already stands for, or to a suggested (proposed or rejected) one are a conflict and the edition is left out.
/// </para>
/// <para>
/// Local decisions (as for TSK: they are not overwritten, also not by "Exakt wie Datei"): a page with <c>UpdatedByUserId</c>, or settings with
/// <c>SettingsByUserId</c>, that differ from the file are kept and listed. The file carries no times, so "newer" cannot be compared; what a
/// seed import wrote is replaced by the file.
/// </para>
/// </summary>
public static class PrintLayoutSeed
{
    public const string Kind = "printLayouts";

    /// <summary>Counts of the import report.</summary>
    public const string EditionsInserted = "editionsInserted";

    public const string EditionsUpdated = "editionsUpdated";
    public const string EditionsUnchanged = "editionsUnchanged";
    public const string EditionsDeleted = "editionsDeleted";
    public const string PagesInserted = "pagesInserted";
    public const string PagesUpdated = "pagesUpdated";
    public const string PagesUnchanged = "pagesUnchanged";
    public const string PagesDeleted = "pagesDeleted";
    public const string Skipped = "skipped";
    public const string Conflicts = "conflicts";

    /// <summary>Lists of the import report.</summary>
    public const string SkippedList = "skippedRows";

    public const string ConflictList = "conflicts";

    /// <summary>Count and list: pages cleared and editions deleted here, which the import leaves away.</summary>
    public const string RemovedHere = "removedHere";

    private const int MaxQuotedWord = 100;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The active editions as seed lines, sorted by key, page and word.</summary>
    public static async Task<PrintLayoutSeedFiles> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        var editions = new List<PrintEditionSeedLine>();
        var pages = new List<PrintPageSeedLine>();
        var breaks = new List<PrintBreakSeedLine>();

        foreach (var local in (await ReadLocalAsync(connection, transaction, token)).Where(l => l.Layout.Data.State == PrintLayoutStates.Active)
                     .OrderBy(l => l.Key.ToString("D"), StringComparer.Ordinal))
        {
            var key = local.Key.ToString("D");
            var data = local.Layout.Data;
            editions.Add(new PrintEditionSeedLine
            {
                Key = key,
                Name = data.Name,
                FirstPage = Text(data.FirstPage),
                LastPage = Text(data.LastPage),
                ColumnsPerPage = Text(data.ColumnsPerPage),
                LinesPerColumn = Text(data.LinesPerColumn),
                ColumnWidthEm = data.ColumnWidthEm.ToString("0.0", CultureInfo.InvariantCulture),
                VersePerLine = Text(data.VersePerLine),
                BookStart = data.BookStart,
                EvenPagesLeft = Text(data.EvenPagesLeft),
                OpenEstimatedPages = Text(data.OpenEstimatedPages),
                Isbns = string.Join(' ', data.Isbns),
                ChapterInMargin = Text(data.ChapterInMargin),
                IndentParagraphs = Text(data.IndentParagraphs),
                VersePerLineChapters = data.VersePerLineChapters,
            });

            var columns = (await PrintLayoutRepository.GetColumnsAsync(connection, transaction, local.Layout.Id, token)).ToLookup(c => c.Page);
            var rows = (await PrintLayoutRepository.GetPagesAsync(connection, transaction, local.Layout.Id, token)).ToDictionary(p => p.Page);
            foreach (var page in rows.Keys.Union(columns.Select(g => g.Key)).Order())
            {
                var first = columns[page].FirstOrDefault(c => c.Column == 1);
                var second = columns[page].FirstOrDefault(c => c.Column == 2);
                pages.Add(new PrintPageSeedLine
                {
                    Key = key,
                    Page = Text(page),
                    LineCount = rows.GetValueOrDefault(page)?.LineCount is { } count ? Text(count) : null,
                    Column1HebRefId = first is null ? null : Text(first.HebRefId),
                    Column1Position = first is null ? null : Text(first.Position),
                    Column1Word = first?.QuotedWord,
                    Column2HebRefId = second is null ? null : Text(second.HebRefId),
                    Column2Position = second is null ? null : Text(second.Position),
                    Column2Word = second?.QuotedWord,
                });
            }

            breaks.AddRange((await PrintLayoutRepository.GetBreaksAsync(connection, transaction, local.Layout.Id, token)).Select(b => new PrintBreakSeedLine
            {
                Key = key,
                HebRefId = Text(b.HebRefId),
                Position = Text(b.Position),
                EmptyLinesBefore = Text(b.EmptyLinesBefore),
                Word = b.QuotedWord,
            }));
        }

        return new PrintLayoutSeedFiles(editions, pages, breaks);
    }

    /// <summary>Path, bytes, hash and line count of each of the three files.</summary>
    public static IEnumerable<(string Path, byte[] Bytes, string Sha256, int Rows)> Serialize(PrintLayoutSeedFiles files)
    {
        var editions = SeedCsv.Serialize<PrintEditionSeedLine, PrintEditionSeedLineMap>(files.Editions);
        var pages = SeedCsv.Serialize<PrintPageSeedLine, PrintPageSeedLineMap>(files.Pages);
        var breaks = SeedCsv.Serialize<PrintBreakSeedLine, PrintBreakSeedLineMap>(files.Breaks);

        yield return (SeedLayout.PrintLayoutEditionsPath, editions.Bytes, editions.Sha256, files.Editions.Count);
        yield return (SeedLayout.PrintLayoutPagesPath, pages.Bytes, pages.Sha256, files.Pages.Count);
        yield return (SeedLayout.PrintLayoutBreaksPath, breaks.Bytes, breaks.Sha256, files.Breaks.Count);
    }

    public static PrintLayoutSeedFiles Parse(byte[] editions, byte[] pages, byte[] breaks) => new(
        SeedCsv.ReadLenient<PrintEditionSeedLine, PrintEditionSeedLineMap>(editions),
        SeedCsv.ReadLenient<PrintPageSeedLine, PrintPageSeedLineMap>(pages),
        SeedCsv.ReadLenient<PrintBreakSeedLine, PrintBreakSeedLineMap>(breaks));

    public static async Task<int> CountEditionsAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default) =>
        await connection.ExecuteScalarAsync<int>(new CommandDefinition("""SELECT count(*)::int4 FROM "unshackled-word"."PrintLayouts" l""", null, transaction,
            cancellationToken: token));

    /// <summary>
    /// Applies the files: see the class remarks. Editions, pages and paragraphs only here stay, unless <paramref name="mirror"/> is set: then
    /// those of active editions are deleted (an edition with suggestions stays). Suggestions are never written. Every changed page gets a
    /// <c>PrintLayoutAudit</c> row with <c>Source = import</c> and no user.
    /// </summary>
    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, PrintLayoutSeedFiles files, bool mirror,
        IProgress<string>? progress, List<int>? changed, CancellationToken token = default)
    {
        var text = PrintBibleText.Create(await PrintBibleTextReader.ReadAsync(connection, transaction, token));
        if (text.Count == 0 && files.Pages.Count + files.Breaks.Count > 0)
        {
            return SeedStepReport.Skip(Kind, "import", SeedSkipReason.NoWords);
        }

        progress?.Report($"Importing {files.Editions.Count} printed editions{(mirror ? " (exactly as the file)" : string.Empty)}");

        var run = new Run(connection, transaction, text, mirror, changed, token);
        await run.ImportAsync(files);

        var report = new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(EditionsInserted, run.EditionsInserted)
            .WithCount(EditionsUpdated, run.EditionsUpdated)
            .WithCount(EditionsUnchanged, run.EditionsUnchanged)
            .WithCount(EditionsDeleted, run.EditionsDeleted)
            .WithCount(PagesInserted, run.PagesInserted)
            .WithCount(PagesUpdated, run.PagesUpdated)
            .WithCount(PagesUnchanged, run.PagesUnchanged)
            .WithCount(PagesDeleted, run.PagesDeleted)
            .WithCount(Skipped, run.SkippedRows.Count)
            .WithCount(Conflicts, run.ConflictRows.Count)
            .WithCount(RemovedHere, run.RemovedRows.Count)
            .AddList(SkippedList, run.SkippedRows, s => s)
            .AddList(ConflictList, run.ConflictRows, s => s)
            .AddList(RemovedHere, run.RemovedRows, s => s);

        progress?.Report(string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));

        return report;
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(bool value) => value ? "true" : "false";

    private static int? Number(string? value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>A setting that older files lack: off if missing, null if unreadable.</summary>
    private static bool? Flag(string? value) => string.IsNullOrEmpty(value) ? false : bool.TryParse(value, out var flag) ? flag : null;

    private sealed record Local(PrintLayout Layout, Guid Key, bool SettingsLocal);

    private static async Task<List<Local>> ReadLocalAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token)
    {
        const string sql = """
                           SELECT l."Id"
                                , l."SeedKey" AS "Key"
                                , l."SettingsByUserId" IS NOT NULL AS "SettingsLocal"
                           FROM "unshackled-word"."PrintLayouts" l
                           ORDER BY l."Id"
                           """;

        var rows = await connection.QueryAsync<(int Id, Guid Key, bool SettingsLocal)>(new CommandDefinition(sql, null, transaction, cancellationToken: token));
        var result = new List<Local>();
        foreach (var row in rows)
        {
            var layout = await PrintLayoutRepository.GetAsync(connection, transaction, row.Id, token);
            if (layout is not null) result.Add(new Local(layout, row.Key, row.SettingsLocal));
        }

        return result;
    }

    /// <summary>A usable line of <c>editions.csv</c>.</summary>
    private sealed record FileEdition(Guid Key, PrintLayoutData Data);

    /// <summary>One page of an edition; two states are equal when nothing has to be written.</summary>
    private sealed record PageState(bool HasRow, int? LineCount, List<RecordedColumn> Columns, List<RecordedBreak> Breaks)
    {
        public bool IsEmpty => !HasRow && Columns.Count == 0 && Breaks.Count == 0;

        public bool Same(PageState other) =>
            HasRow == other.HasRow && LineCount == other.LineCount && Columns.SequenceEqual(other.Columns) && Breaks.SequenceEqual(other.Breaks);
    }

    private sealed class Run(IDbConnection connection, IDbTransaction transaction, PrintBibleText text, bool mirror, List<int>? changed,
        CancellationToken token)
    {
        public int EditionsInserted, EditionsUpdated, EditionsUnchanged, EditionsDeleted, PagesInserted, PagesUpdated, PagesUnchanged, PagesDeleted;
        public readonly List<string> SkippedRows = [];
        public readonly List<string> ConflictRows = [];
        public readonly List<string> RemovedRows = [];

        public async Task ImportAsync(PrintLayoutSeedFiles files)
        {
            var locals = await ReadLocalAsync(connection, transaction, token);
            var (editions, seenKeys, unreadableKey) = Editions(files.Editions);
            var pageLines = files.Pages.ToLookup(l => Guid.TryParse(l.Key, out var key) ? key : Guid.Empty);
            var breakLines = files.Breaks.ToLookup(l => Guid.TryParse(l.Key, out var key) ? key : Guid.Empty);

            foreach (var group in pageLines.Where(g => !seenKeys.Contains(g.Key)))
            {
                SkippedRows.AddRange(group.Select(l => $"page {l.Page} of '{l.Key}': no such edition in editions.csv"));
            }

            foreach (var group in breakLines.Where(g => !seenKeys.Contains(g.Key)))
            {
                SkippedRows.AddRange(group.Select(l => $"paragraph {l.HebRefId}/{l.Position} of '{l.Key}': no such edition in editions.csv"));
            }

            // Keys first, so that an ISBN never takes an edition away from the line that names its key. Local editions of skipped lines are
            // claimed too: a bad line must not delete anything.
            var claimed = locals.Where(l => seenKeys.Contains(l.Key)).Select(l => l.Layout.Id).ToHashSet();
            var deleted = await DeletedHereAsync();
            var matched = new List<(FileEdition File, Local? Local)>();
            foreach (var edition in editions)
            {
                var local = locals.FirstOrDefault(l => l.Key == edition.Key);
                if (local is null)
                {
                    var holders = locals
                        .Where(l => l.Layout.Data.State != PrintLayoutStates.Rejected && l.Layout.Data.Isbns.Intersect(edition.Data.Isbns).Any())
                        .ToList();
                    if (holders.Count > 1 || (holders.Count == 1 && claimed.Contains(holders[0].Layout.Id)))
                    {
                        ConflictRows.Add($"'{edition.Data.Name}': its ISBNs belong to {(holders.Count > 1 ? "several editions" : "another edition")} here; left out");
                        holders.ForEach(h => claimed.Add(h.Layout.Id));
                        continue;
                    }

                    local = holders.FirstOrDefault();
                    if (local is null && deleted.Any(d => d.Key == edition.Key || d.Isbns.Intersect(edition.Data.Isbns).Any()))
                    {
                        RemovedRows.Add($"'{edition.Data.Name}': deleted here; not created again");
                        continue;
                    }
                }

                if (local is not null)
                {
                    claimed.Add(local.Layout.Id);
                    if (local.Layout.Data.State != PrintLayoutStates.Active)
                    {
                        ConflictRows.Add($"'{edition.Data.Name}': here it is a {local.Layout.Data.State} edition of a user; left out");
                        continue;
                    }
                }

                matched.Add((edition, local));
            }

            // Delete before writing, so that the ISBNs of a removed edition are free.
            if (mirror) await DeleteOthersAsync(locals, claimed, unreadableKey);

            foreach (var (file, local) in matched)
            {
                token.ThrowIfCancellationRequested();
                await ImportEditionAsync(file, local, pageLines[file.Key].ToList(), breakLines[file.Key].ToList());
            }
        }

        private (List<FileEdition> Editions, HashSet<Guid> SeenKeys, bool UnreadableKey) Editions(List<PrintEditionSeedLine> lines)
        {
            var editions = new List<FileEdition>();
            var seen = new HashSet<Guid>();
            var unreadable = false;

            foreach (var line in lines)
            {
                var label = $"edition '{line.Name}'";
                if (!Guid.TryParse(line.Key, out var key) || key == Guid.Empty)
                {
                    unreadable = true;
                    SkippedRows.Add($"{label}: invalid key '{line.Key}'");
                    continue;
                }

                if (!seen.Add(key))
                {
                    SkippedRows.Add($"{label}: duplicate key in the file");
                    continue;
                }

                if (Number(line.FirstPage) is not { } first || Number(line.LastPage) is not { } last
                    || Number(line.ColumnsPerPage) is not { } columns || Number(line.LinesPerColumn) is not { } linesPerColumn
                    || !decimal.TryParse(line.ColumnWidthEm, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var width)
                    || !bool.TryParse(line.VersePerLine, out var versePerLine) || !bool.TryParse(line.EvenPagesLeft, out var evenPagesLeft)
                    || !bool.TryParse(line.OpenEstimatedPages, out var openEstimated)
                    || Flag(line.ChapterInMargin) is not { } chapterInMargin || Flag(line.IndentParagraphs) is not { } indentParagraphs)
                {
                    SkippedRows.Add($"{label}: a number or true/false value is missing or unreadable");
                    continue;
                }

                var (data, problem) = PrintLayoutService.Parse(new SavePrintLayoutRequest
                {
                    Name = line.Name,
                    FirstPage = first,
                    LastPage = last,
                    ColumnsPerPage = columns,
                    LinesPerColumn = linesPerColumn,
                    ColumnWidthEm = width,
                    VersePerLine = versePerLine,
                    BookStart = line.BookStart,
                    EvenPagesLeft = evenPagesLeft,
                    OpenEstimatedPages = openEstimated,
                    ChapterInMargin = chapterInMargin,
                    IndentParagraphs = indentParagraphs,
                    VersePerLineChapters = line.VersePerLineChapters,
                    Isbns = (line.Isbns ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList<string?>(),
                });
                if (data is null)
                {
                    SkippedRows.Add($"{label}: {problem!.Message}");
                    continue;
                }

                editions.Add(new FileEdition(key, data with { State = PrintLayoutStates.Active }));
            }

            return (editions, seen, unreadable);
        }

        private async Task DeleteOthersAsync(List<Local> locals, HashSet<int> claimed, bool unreadableKey)
        {
            const string proposals = """SELECT count(*)::int4 FROM "unshackled-word"."PrintLayoutProposals" p WHERE p."PrintLayoutId" = @Id""";
            const string delete = """DELETE FROM "unshackled-word"."PrintLayouts" l WHERE l."Id" = @Id""";

            foreach (var local in locals.Where(l => l.Layout.Data.State == PrintLayoutStates.Active && !claimed.Contains(l.Layout.Id)))
            {
                var id = local.Layout.Id;
                if (unreadableKey)
                {
                    ConflictRows.Add($"'{local.Layout.Data.Name}': not deleted, because a line of editions.csv has no readable key");
                    continue;
                }

                await PrintLayoutRepository.GetAsync(connection, transaction, id, token, forUpdate: true);
                if (await ScalarAsync<int>(proposals, new { Id = id }) > 0)
                {
                    ConflictRows.Add($"'{local.Layout.Data.Name}': not in the file, but kept because it has suggestions");
                    continue;
                }

                var states = await StatesAsync(local.Layout);
                var next = states.ToDictionary(s => s.Key, _ => new PageState(false, null, [], []));
                await AuditAsync(id, states, next, states.Keys.Order().ToList());
                await ExecuteAsync(delete, new { Id = id });

                EditionsDeleted++;
                PagesDeleted += states.Count;
                changed?.Add(id);
            }
        }

        private async Task ImportEditionAsync(FileEdition file, Local? local, List<PrintPageSeedLine> pageLines, List<PrintBreakSeedLine> breakLines)
        {
            var name = $"'{file.Data.Name}'";
            var id = local?.Layout.Id ?? 0;
            if (local is not null) await PrintLayoutRepository.GetAsync(connection, transaction, id, token, forUpdate: true);

            IReadOnlyList<RecordedColumn> columns = local is null ? [] : await PrintLayoutRepository.GetColumnsAsync(connection, transaction, id, token);
            IReadOnlyList<RecordedBreak> breaks = local is null ? [] : await PrintLayoutRepository.GetBreaksAsync(connection, transaction, id, token);
            IReadOnlyList<RecordedPage> rows = local is null ? [] : await PrintLayoutRepository.GetPagesAsync(connection, transaction, id, token);
            var cleared = local is null ? [] : await ClearedPagesAsync(id);
            var decided = local is null ? [] : await LocalPagesAsync(id);
            decided.UnionWith(cleared);

            var filePages = new HashSet<int>();
            var unreadablePage = false;
            var candidates = new List<PrintPageSeedLine>();
            foreach (var line in pageLines)
            {
                if (Number(line.Page) is not { } page)
                {
                    unreadablePage = true;
                    SkippedRows.Add($"{name}: unreadable page number '{line.Page}'");
                }
                else if (!filePages.Add(page))
                {
                    SkippedRows.Add($"{name} page {page}: a second time in the file");
                }
                else
                {
                    candidates.Add(line);
                }
            }

            // Settings: kept when they were set here, or when recorded pages that stay would have no place in the new ones.
            var data = file.Data;
            var settingsDiffer = false;
            var isbns = await FreeIsbnsAsync(local?.Layout.Id, file.Data, name);
            if (local is not null)
            {
                var wanted = data with { Isbns = isbns };
                settingsDiffer = !SameSettings(wanted, local.Layout.Data);
                bool Stays(int page) => decided.Contains(page) || (!mirror && !filePages.Contains(page));
                var stays = rows.Select(r => r.Page).Concat(columns.Select(c => c.Page)).Where(Stays);
                var outside = stays.Any(p => PrintPagePlanner.InRange(local.Layout.Data, p) && !PrintPagePlanner.InRange(wanted, p))
                    || columns.Any(c => c.Column > wanted.ColumnsPerPage && c.Column <= local.Layout.Data.ColumnsPerPage && Stays(c.Page))
                    || rows.Any(r => r.LineCount > wanted.LinesPerColumn && r.LineCount <= local.Layout.Data.LinesPerColumn && Stays(r.Page));

                if (settingsDiffer && (local.SettingsLocal || outside))
                {
                    ConflictRows.Add(local.SettingsLocal
                        ? $"{name}: settings or ISBNs were changed here; kept"
                        : $"{name}: settings kept, recorded pages here would not fit the new ones");
                    settingsDiffer = false;
                    data = local.Layout.Data;
                }
                else
                {
                    data = wanted;
                }
            }
            else
            {
                data = data with { Isbns = isbns };
            }

            // Columns and line counts. A page that fails and exists here keeps its local state, which the others are then checked against.
            var keepLocal = decided.ToHashSet();
            var refused = new Dictionary<int, string>();
            Dictionary<int, (int? LineCount, List<RecordedColumn> Columns)> accepted;
            List<RecordedColumn> target;
            bool again;
            do
            {
                again = false;
                accepted = [];
                var replaced = candidates.Select(l => Number(l.Page)!.Value).Where(p => !keepLocal.Contains(p)).ToHashSet();
                target = columns.Where(c => !replaced.Contains(c.Page) && !(mirror && !filePages.Contains(c.Page) && !unreadablePage)).ToList();

                foreach (var line in candidates.OrderBy(l => Number(l.Page)!.Value))
                {
                    var page = Number(line.Page)!.Value;
                    if (keepLocal.Contains(page) || refused.ContainsKey(page)) continue;

                    var (state, problem) = Page(data, target, page, line);
                    if (problem is null)
                    {
                        accepted[page] = state;
                        target.AddRange(state.Columns);
                        continue;
                    }

                    refused[page] = problem;
                    if (rows.Any(r => r.Page == page) || columns.Any(c => c.Page == page))
                    {
                        keepLocal.Add(page);
                        again = true;
                        break;
                    }
                }
            } while (again);

            SkippedRows.AddRange(refused.OrderBy(r => r.Key).Select(r => $"{name} page {r.Key}: {r.Value}"));

            // Paragraphs belong to the page their word is on, with the columns as they will be. A page cleared here has none: those of the
            // file tell its paragraphs from the ones of its neighbours.
            var pageOf = PageFinder(data, target.Concat(candidates
                .Where(l => cleared.Contains(Number(l.Page)!.Value))
                .SelectMany(l => Page(data, target, Number(l.Page)!.Value, l).State.Columns)).ToList());

            var fileBreaks = new Dictionary<(int, int), RecordedBreak>();
            var unreadableBreak = false;
            var skippedBreaks = new HashSet<(int, int)>();
            foreach (var line in breakLines)
            {
                var label = $"{name} paragraph {line.HebRefId}/{line.Position}";
                if (Number(line.HebRefId) is not { } hebRefId || Number(line.Position) is not { } position)
                {
                    unreadableBreak = true;
                    SkippedRows.Add($"{label}: unreadable word");
                    continue;
                }

                var problem = Number(line.EmptyLinesBefore) is not { } empty
                    ? "unreadable number of empty lines"
                    : PrintPagePlanner.CheckBreak(text, new PrintPageBreakRequest { HebRefId = hebRefId, Position = position, EmptyLinesBefore = empty }).Problem?.Message
                      ?? (line.Word is not { Length: > 0 and <= MaxQuotedWord } ? "quoted word missing or too long" : null);
                if (problem is null && !fileBreaks.TryAdd((hebRefId, position), new RecordedBreak(hebRefId, position, Number(line.EmptyLinesBefore)!.Value, line.Word!)))
                {
                    problem = "a second time in the file";
                }

                if (problem is not null)
                {
                    skippedBreaks.Add((hebRefId, position));
                    SkippedRows.Add($"{label}: {problem}");
                }
            }

            // The states of the pages before and after.
            var before = States(rows, columns, breaks, pageOf);
            var after = before.ToDictionary(s => s.Key, s => s.Value with { Columns = [.. s.Value.Columns], Breaks = [.. s.Value.Breaks] });
            var fileBreaksByPage = fileBreaks.Values.ToLookup(b => pageOf(b.HebRefId, b.Position));
            var conflicts = new HashSet<int>();
            var leftEmpty = new HashSet<int>();

            PageState Of(int page) => after.GetValueOrDefault(page) ?? new PageState(false, null, [], []);

            foreach (var line in candidates)
            {
                var page = Number(line.Page)!.Value;
                if (cleared.Contains(page))
                {
                    leftEmpty.Add(page);
                    continue;
                }

                if (decided.Contains(page))
                {
                    var (state, problem) = Page(data, [], page, line);
                    var here = Of(page);
                    var wanted = fileBreaksByPage[page].ToList();
                    if (problem is not null || here.LineCount != state.LineCount || !here.Columns.SequenceEqual(state.Columns) || !wanted.All(here.Breaks.Contains))
                    {
                        conflicts.Add(page);
                    }
                }
                else if (accepted.TryGetValue(page, out var state))
                {
                    // the paragraphs of a replaced page follow below; skipped lines of the file delete nothing
                    var kept = Of(page).Breaks.Where(b => unreadableBreak || skippedBreaks.Contains((b.HebRefId, b.Position))).ToList();
                    after[page] = new PageState(true, state.LineCount, state.Columns, kept);
                }
            }

            if (mirror && !unreadablePage)
            {
                foreach (var page in after.Keys.Where(p => !filePages.Contains(p)).ToList())
                {
                    after[page] = new PageState(false, null, [],
                        after[page].Breaks.Where(b => unreadableBreak || skippedBreaks.Contains((b.HebRefId, b.Position)) || fileBreaks.ContainsKey((b.HebRefId, b.Position))).ToList());
                }
            }

            foreach (var item in fileBreaks.Values)
            {
                var page = pageOf(item.HebRefId, item.Position);
                if (cleared.Contains(page))
                {
                    leftEmpty.Add(page);
                    continue;
                }

                var there = before.GetValueOrDefault(page)?.Breaks.FirstOrDefault(b => b.HebRefId == item.HebRefId && b.Position == item.Position);
                if (decided.Contains(page))
                {
                    if (there != item) conflicts.Add(page);
                    continue;
                }

                var state = Of(page);
                state.Breaks.RemoveAll(b => b.HebRefId == item.HebRefId && b.Position == item.Position);
                state.Breaks.Add(item);
                after[page] = state;
            }

            foreach (var state in after.Values)
            {
                state.Breaks.Sort((a, b) => (a.HebRefId, a.Position).CompareTo((b.HebRefId, b.Position)));
            }

            RemovedRows.AddRange(leftEmpty.Order().Select(p => $"{name} page {p}: cleared here; left empty"));
            ConflictRows.AddRange(conflicts.Order().Select(p => $"{name} page {p}: changed here, the file differs; kept"));

            var written = new List<int>();
            foreach (var page in before.Keys.Union(after.Keys).Order())
            {
                var old = before.GetValueOrDefault(page) ?? new PageState(false, null, [], []);
                var now = Of(page);
                if (old.Same(now))
                {
                    if (filePages.Contains(page) && !cleared.Contains(page) && !conflicts.Contains(page) && !refused.ContainsKey(page)) PagesUnchanged++;
                    continue;
                }

                written.Add(page);
                if (old.IsEmpty) PagesInserted++;
                else if (now.IsEmpty) PagesDeleted++;
                else PagesUpdated++;
            }

            var isNew = local is null;
            if (isNew)
            {
                id = await InsertEditionAsync(file.Key, data);
                EditionsInserted++;
            }
            else
            {
                // An edition found by its ISBN takes over the key of the file.
                if (local!.Key != file.Key)
                {
                    await ExecuteAsync("""UPDATE "unshackled-word"."PrintLayouts" SET "SeedKey" = @Key WHERE "Id" = @Id""", new { Id = id, file.Key });
                }

                if (settingsDiffer)
                {
                    await UpdateEditionAsync(id, data);
                    EditionsUpdated++;
                }
                else
                {
                    EditionsUnchanged++;
                }
            }

            if (written.Count > 0)
            {
                await WritePagesAsync(id, before, after, written);
                await AuditAsync(id, before, after, written);
            }

            if (isNew || settingsDiffer || written.Count > 0) changed?.Add(id);
        }

        /// <summary>The line count and columns of a file page, checked like a saved page; the quoted words are those of the file.</summary>
        private ((int? LineCount, List<RecordedColumn> Columns) State, string? Problem) Page(PrintLayoutData data, IReadOnlyCollection<RecordedColumn> others,
            int page, PrintPageSeedLine line)
        {
            (int?, List<RecordedColumn>) empty = (null, []);
            var lineCount = Number(line.LineCount);
            if (!string.IsNullOrEmpty(line.LineCount) && lineCount is null) return (empty, "unreadable line count");

            var inputs = new List<PrintPageColumnRequest>();
            var words = new Dictionary<int, string>();
            foreach (var (column, hebRefId, position, word) in new[]
                     {
                         (1, line.Column1HebRefId, line.Column1Position, line.Column1Word),
                         (2, line.Column2HebRefId, line.Column2Position, line.Column2Word),
                     })
            {
                if (string.IsNullOrEmpty(hebRefId) && string.IsNullOrEmpty(position) && string.IsNullOrEmpty(word)) continue;
                if (Number(hebRefId) is not { } verse || Number(position) is not { } at || word is not { Length: > 0 and <= MaxQuotedWord })
                {
                    return (empty, $"column {column} is incomplete");
                }

                inputs.Add(new PrintPageColumnRequest { Column = column, HebRefId = verse, Position = at });
                words[column] = word;
            }

            var check = PrintPagePlanner.CheckColumns(text, data, others, page, lineCount, inputs, null);

            return check.Problem is not null
                ? (empty, check.Problem.Message)
                : ((lineCount, check.Columns.Values.Select(c => c.Column with { QuotedWord = words[c.Column.Column] }).ToList()), null);
        }

        private static Dictionary<int, PageState> States(IReadOnlyList<RecordedPage> rows, IReadOnlyList<RecordedColumn> columns,
            IReadOnlyList<RecordedBreak> breaks, Func<int, int, int> pageOf)
        {
            var columnsByPage = columns.ToLookup(c => c.Page);
            var breaksByPage = breaks.ToLookup(b => pageOf(b.HebRefId, b.Position));
            var rowsByPage = rows.ToDictionary(r => r.Page);

            return rowsByPage.Keys.Union(columnsByPage.Select(g => g.Key)).Union(breaksByPage.Select(g => g.Key)).ToDictionary(
                p => p,
                p => new PageState(rowsByPage.ContainsKey(p), rowsByPage.GetValueOrDefault(p)?.LineCount,
                    columnsByPage[p].OrderBy(c => c.Column).ToList(),
                    breaksByPage[p].OrderBy(b => b.HebRefId).ThenBy(b => b.Position).ToList()));
        }

        private static bool SameSettings(PrintLayoutData a, PrintLayoutData b) =>
            a.Isbns.SequenceEqual(b.Isbns) && a with { Isbns = b.Isbns } == b;

        /// <summary>The ISBNs of the file without those another edition here holds.</summary>
        private async Task<IReadOnlyList<string>> FreeIsbnsAsync(int? ownId, PrintLayoutData data, string name)
        {
            const string sql = """
                               SELECT i."Isbn13"::text
                               FROM "unshackled-word"."PrintLayoutIsbns" i
                               WHERE 1=1
                                   AND i."Isbn13" = ANY(@Isbns)
                                   AND i."PrintLayoutId" IS DISTINCT FROM @OwnId::int4
                                   AND NOT i."Rejected"
                               """;

            var taken = (await connection.QueryAsync<string>(new CommandDefinition(sql, new { Isbns = data.Isbns.ToArray(), OwnId = ownId }, transaction,
                cancellationToken: token))).ToHashSet();
            ConflictRows.AddRange(taken.Order().Select(isbn => $"{name}: ISBN {isbn} belongs to another edition; not taken over"));

            return data.Isbns.Where(i => !taken.Contains(i)).ToList();
        }

        private async Task<HashSet<int>> LocalPagesAsync(int id) =>
            (await connection.QueryAsync<int>(new CommandDefinition(
                """SELECT p."Page" FROM "unshackled-word"."PrintLayoutPages" p WHERE p."PrintLayoutId" = @Id AND p."UpdatedByUserId" IS NOT NULL""",
                new { Id = id }, transaction, cancellationToken: token))).ToHashSet();

        private async Task<HashSet<int>> ClearedPagesAsync(int id) =>
            (await connection.QueryAsync<int>(new CommandDefinition(
                """SELECT p."Page" FROM "unshackled-word"."PrintLayoutClearedPages" p WHERE p."PrintLayoutId" = @Id""",
                new { Id = id }, transaction, cancellationToken: token))).ToHashSet();

        private async Task<List<(Guid Key, string[] Isbns)>> DeletedHereAsync() =>
            (await connection.QueryAsync<(Guid Key, string[] Isbns)>(new CommandDefinition(
                """SELECT d."SeedKey", d."Isbns" FROM "unshackled-word"."PrintLayoutDeletedEditions" d""",
                null, transaction, cancellationToken: token))).AsList();

        private async Task<Dictionary<int, PageState>> StatesAsync(PrintLayout layout)
        {
            var columns = await PrintLayoutRepository.GetColumnsAsync(connection, transaction, layout.Id, token);

            return States(
                await PrintLayoutRepository.GetPagesAsync(connection, transaction, layout.Id, token),
                columns,
                await PrintLayoutRepository.GetBreaksAsync(connection, transaction, layout.Id, token),
                PageFinder(layout.Data, columns));
        }

        /// <summary>The page a word is on, with these recorded columns.</summary>
        private Func<int, int, int> PageFinder(PrintLayoutData data, IReadOnlyCollection<RecordedColumn> columns)
        {
            if (text.Count == 0) return (_, _) => data.FirstPage;

            var edition = new PrintColumnEstimator.Edition(data.FirstPage, data.LastPage, data.ColumnsPerPage, data.BookStart, data.EvenPagesLeft);
            var starts = PrintColumnEstimator.Estimate(text, edition, columns).Columns
                .Select(c => (c.Page, text.Find(c.HebRefId, c.Position).Index))
                .ToList();

            return (hebRefId, position) =>
            {
                var index = text.Find(hebRefId, position).Index;
                var page = data.FirstPage;
                foreach (var start in starts)
                {
                    if (start.Index <= index && start.Page > page) page = start.Page;
                }

                return page;
            };
        }

        private async Task<int> InsertEditionAsync(Guid key, PrintLayoutData data)
        {
            const string sql = """
                               INSERT INTO "unshackled-word"."PrintLayouts"
                                   ("SeedKey", "Name", "FirstPage", "LastPage", "ColumnsPerPage", "LinesPerColumn", "ColumnWidthEm", "VersePerLine",
                                    "BookStart", "EvenPagesLeft", "OpenEstimatedPages", "ChapterInMargin", "IndentParagraphs", "VersePerLineChapters", "State")
                               VALUES
                                   (@Key, @Name, @FirstPage, @LastPage, @ColumnsPerPage, @LinesPerColumn, @ColumnWidthEm, @VersePerLine,
                                    @BookStart, @EvenPagesLeft, @OpenEstimatedPages, @ChapterInMargin, @IndentParagraphs, @VersePerLineChapters, 'active')
                               RETURNING "Id"
                               """;

            var id = await ScalarAsync<int>(sql, Fields(data, key));
            await InsertIsbnsAsync(id, data.Isbns);

            return id;
        }

        private async Task UpdateEditionAsync(int id, PrintLayoutData data)
        {
            const string sql = """
                               UPDATE "unshackled-word"."PrintLayouts" l
                               SET "Name" = @Name
                                 , "FirstPage" = @FirstPage
                                 , "LastPage" = @LastPage
                                 , "ColumnsPerPage" = @ColumnsPerPage
                                 , "LinesPerColumn" = @LinesPerColumn
                                 , "ColumnWidthEm" = @ColumnWidthEm
                                 , "VersePerLine" = @VersePerLine
                                 , "BookStart" = @BookStart
                                 , "EvenPagesLeft" = @EvenPagesLeft
                                 , "OpenEstimatedPages" = @OpenEstimatedPages
                                 , "ChapterInMargin" = @ChapterInMargin
                                 , "IndentParagraphs" = @IndentParagraphs
                                 , "VersePerLineChapters" = @VersePerLineChapters
                                 , "UpdatedAt" = clock_timestamp()
                               WHERE 1=1
                                   AND l."Id" = @Id
                               """;

            await ExecuteAsync(sql, Fields(data, id: id));
            await ExecuteAsync("""DELETE FROM "unshackled-word"."PrintLayoutIsbns" WHERE "PrintLayoutId" = @Id""", new { Id = id });
            await InsertIsbnsAsync(id, data.Isbns);
        }

        private static object Fields(PrintLayoutData data, Guid key = default, int id = 0) => new
        {
            Id = id,
            Key = key,
            data.Name,
            data.FirstPage,
            data.LastPage,
            data.ColumnsPerPage,
            data.LinesPerColumn,
            data.ColumnWidthEm,
            data.VersePerLine,
            data.BookStart,
            data.EvenPagesLeft,
            data.OpenEstimatedPages,
            data.ChapterInMargin,
            data.IndentParagraphs,
            data.VersePerLineChapters,
        };

        private async Task InsertIsbnsAsync(int id, IReadOnlyList<string> isbns)
        {
            foreach (var isbn in isbns.Order(StringComparer.Ordinal))
            {
                await ExecuteAsync("""INSERT INTO "unshackled-word"."PrintLayoutIsbns" ("Isbn13", "PrintLayoutId") VALUES (@Isbn, @Id)""",
                    new { Id = id, Isbn = isbn });
            }
        }

        private async Task WritePagesAsync(int id, Dictionary<int, PageState> before, Dictionary<int, PageState> after, List<int> pages)
        {
            const string deleteBreak = """
                                       DELETE FROM "unshackled-word"."PrintLayoutBreaks" b
                                       WHERE b."PrintLayoutId" = @Id AND b."HebRefId" = @HebRefId AND b."Position" = @Position
                                       """;
            const string insertBreak = """
                                       INSERT INTO "unshackled-word"."PrintLayoutBreaks" ("PrintLayoutId", "HebRefId", "Position", "EmptyLinesBefore", "QuotedWord")
                                       VALUES (@Id, @HebRefId, @Position, @EmptyLinesBefore, @QuotedWord)
                                       """;
            const string insertColumn = """
                                        INSERT INTO "unshackled-word"."PrintLayoutColumns"
                                            ("PrintLayoutId", "Page", "Column", "StartHebRefId", "StartPosition", "QuotedWord")
                                        VALUES (@Id, @Page, @Column, @HebRefId, @Position, @QuotedWord)
                                        """;
            // no user: a later import may replace the page
            const string upsertPage = """
                                      INSERT INTO "unshackled-word"."PrintLayoutPages" ("PrintLayoutId", "Page", "LineCount", "UpdatedAt", "UpdatedByUserId")
                                      VALUES (@Id, @Page, @LineCount, clock_timestamp(), NULL)
                                      ON CONFLICT ("PrintLayoutId", "Page") DO UPDATE
                                          SET "LineCount" = EXCLUDED."LineCount"
                                            , "UpdatedAt" = EXCLUDED."UpdatedAt"
                                            , "UpdatedByUserId" = NULL
                                      """;

            await ExecuteAsync("""UPDATE "unshackled-word"."PrintLayouts" SET "UpdatedAt" = clock_timestamp() WHERE "Id" = @Id""", new { Id = id });

            // Delete everything first: a start may move from one page to another.
            foreach (var page in pages)
            {
                await ExecuteAsync("""DELETE FROM "unshackled-word"."PrintLayoutColumns" WHERE "PrintLayoutId" = @Id AND "Page" = @Page""",
                    new { Id = id, Page = page });
                foreach (var item in before.GetValueOrDefault(page)?.Breaks ?? [])
                {
                    await ExecuteAsync(deleteBreak, new { Id = id, item.HebRefId, item.Position });
                }
            }

            foreach (var page in pages)
            {
                var state = after[page];
                foreach (var column in state.Columns)
                {
                    await ExecuteAsync(insertColumn, new { Id = id, column.Page, column.Column, column.HebRefId, column.Position, column.QuotedWord });
                }

                foreach (var item in state.Breaks)
                {
                    await ExecuteAsync(insertBreak, new { Id = id, item.HebRefId, item.Position, item.EmptyLinesBefore, item.QuotedWord });
                }

                await ExecuteAsync(state.HasRow
                        ? upsertPage
                        : """DELETE FROM "unshackled-word"."PrintLayoutPages" WHERE "PrintLayoutId" = @Id AND "Page" = @Page""",
                    new { Id = id, Page = page, state.LineCount });
            }
        }

        private async Task AuditAsync(int id, Dictionary<int, PageState> before, Dictionary<int, PageState> after, List<int> pages)
        {
            const string sql = """
                               INSERT INTO "unshackled-word"."PrintLayoutAudit" ("PrintLayoutId", "Page", "Before", "After", "UserId", "At", "Source")
                               VALUES (@Id, @Page, CAST(@Before AS jsonb), CAST(@After AS jsonb), NULL, now(), @Source)
                               """;

            string Snapshot(Dictionary<int, PageState> states, int page)
            {
                var state = states.GetValueOrDefault(page) ?? new PageState(false, null, [], []);
                var next = states.GetValueOrDefault(page + 1)?.Columns.FirstOrDefault(c => c.Column == 1);

                return JsonSerializer.Serialize(new PrintPageSnapshot(state.LineCount, state.Columns, next, state.Breaks), Json);
            }

            foreach (var page in pages)
            {
                await ExecuteAsync(sql, new
                {
                    Id = id, Page = page, Before = Snapshot(before, page), After = Snapshot(after, page), Source = PrintLayoutAuditSources.Import,
                });
            }
        }

        private Task<int> ExecuteAsync(string sql, object parameters) =>
            connection.ExecuteAsync(new CommandDefinition(sql, parameters, transaction, cancellationToken: token));

        private Task<T?> ScalarAsync<T>(string sql, object parameters) =>
            connection.ExecuteScalarAsync<T>(new CommandDefinition(sql, parameters, transaction, cancellationToken: token));
    }
}
