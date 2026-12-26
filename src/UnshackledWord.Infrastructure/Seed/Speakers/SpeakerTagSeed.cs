using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Repositories;
using UnshackledWord.Infrastructure.Speakers;

namespace UnshackledWord.Infrastructure.Seed.Speakers;

/// <summary>
/// Reads and applies the seed of our own speaker layer (roadmap 0041.9, docs/roadmaps/0041-speaker-colors/03b-seed.md): <c>SpeakerWordTags</c>,
/// <c>SpeakerRunItems</c> (without superseded ones) and the speakers created in the app. The export never reads <c>SpeakerSourceWords</c>,
/// <c>SpeakerSourceNames</c> or the stored speakers before and after of an item, so nothing of the downloaded data and no user reaches the files.
/// Import rules: what a person decided here is kept; what an import wrote is replaced by the next file; no local row the files lack is deleted.
/// Every method runs on a given connection so the database tests can roll back.
/// </summary>
public static class SpeakerTagSeed
{
    public const string Kind = "speaker-tags";
    public const string ImportAction = "tags_imported";

    /// <summary>Confirmed tags of the files.</summary>
    public const string Inserted = "inserted";

    public const string Updated = "updated";
    public const string Unchanged = "unchanged";

    /// <summary>Confirmed tags of the files that a decision made here stands against.</summary>
    public const string Kept = "kept";

    /// <summary>Lines of any file whose word is gone or changed, or whose speaker is unknown here.</summary>
    public const string Skipped = "skipped";

    public const string ProposalsInserted = "proposalsInserted";
    public const string ProposalsKept = "proposalsKept";
    public const string ItemsInserted = "itemsInserted";
    public const string ItemsUpdated = "itemsUpdated";
    public const string ItemsUnchanged = "itemsUnchanged";
    public const string ItemsKept = "itemsKept";
    public const string SpeakersInserted = "speakersInserted";
    public const string TagsCount = "tags";
    public const string ItemsCount = "items";
    public const string SpeakersCount = "speakers";
    public const string SkippedList = "skippedRows";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---- export ------------------------------------------------------------------------------------------------------------------

    public const string ExportTagsSql = """
                                        SELECT t."LxxRefId"
                                             , t."Position"
                                             , t."Occurrence"
                                             , t."WordHash"
                                             , t."Status"
                                             , COALESCE(s."Key", '') "Speaker"
                                             , t."Source"
                                        FROM "unshackled-word"."SpeakerWordTags" t
                                            LEFT JOIN "unshackled-word"."Speakers" s ON s."Id" = t."SpeakerId"
                                        ORDER BY t."LxxRefId", t."Position", t."Occurrence", t."Status" COLLATE "C"
                                        """;

    // only the addresses of the words leave the database: "before" and "after" hold values of the downloaded data
    public const string ExportItemsSql = """
                                         SELECT i."BibleBookId"
                                              , i."Chapter"
                                              , i."Kind"
                                              , COALESCE(s."Key", '') "Speaker"
                                              , COALESCE(i."Name", '') "Name"
                                              , COALESCE(i."Confidence", '') "Confidence"
                                              , COALESCE(i."Reason", '') "Reason"
                                              , COALESCE(i."State", '') "State"
                                              , COALESCE(f."Key", '') "FinalSpeaker"
                                              , (SELECT string_agg(concat_ws('.', w.value ->> 'lxxRefId', w.value ->> 'position', w.value ->> 'occurrence'), ' ' ORDER BY w.ordinality)
                                                 FROM jsonb_array_elements(i."Words") WITH ORDINALITY w) "Words"
                                         FROM "unshackled-word"."SpeakerRunItems" i
                                             LEFT JOIN "unshackled-word"."Speakers" s ON s."Id" = i."SpeakerId"
                                             LEFT JOIN "unshackled-word"."Speakers" f ON f."Id" = i."FinalSpeakerId"
                                         WHERE i."State" IS DISTINCT FROM 'superseded'
                                         """;

    public const string ExportSpeakersSql = """
                                            SELECT s."Key"
                                                 , s."NameDe"
                                                 , s."NameEn"
                                                 , s."ColorRank"
                                            FROM "unshackled-word"."Speakers" s
                                            WHERE s."AppCreated"
                                            ORDER BY s."ColorRank", s."Key" COLLATE "C"
                                            """;

    /// <summary>The lines of the three files in their fixed order. <paramref name="listedKeys"/> are the keys of <c>speakers.csv</c>.</summary>
    public static async Task<SpeakerTagSeedData> ReadAsync(IDbConnection connection, IDbTransaction? transaction, IReadOnlySet<string> listedKeys,
        CancellationToken token = default)
    {
        var tags = (await connection.QueryAsync<SpeakerTagSeedLine>(new CommandDefinition(ExportTagsSql, null, transaction, cancellationToken: token))).ToList();
        var items = (await connection.QueryAsync<SpeakerRunItemSeedLine>(new CommandDefinition(ExportItemsSql, null, transaction, cancellationToken: token))).ToList();
        var speakers = (await connection.QueryAsync<SpeakerSeedLine>(new CommandDefinition(ExportSpeakersSql, null, transaction, cancellationToken: token)))
            .Where(s => !listedKeys.Contains(s.Key))
            .ToList();

        // the items hold no hash of their words: it is that of the STEP word
        var addresses = items.Select(i => (Item: i, Words: i.Words.Split(' ').Select(Address).ToList())).ToList();
        var hashes = (await StepWordsAsync(connection, transaction, addresses.SelectMany(a => a.Words.Select(w => w.LxxRefId)), token))
            .ToDictionary(w => (w.LxxRefId, w.Position, w.Occurrence), w => SourceKey.Hash(w.Text));
        var lines = new List<(SpeakerRunItemSeedLine Line, (int, int, short) First)>();
        foreach (var (item, words) in addresses)
        {
            if (!words.All(w => hashes.ContainsKey(w)))
            {
                continue;
            }

            item.Words = SpeakerTagSeedFiles.FormatWords(words.Select(w => new SpeakerSeedWord(w.LxxRefId, w.Position, w.Occurrence, hashes[w])));
            lines.Add((item, words[0]));
        }

        var ordered = lines.OrderBy(l => l.Line.BibleBookId).ThenBy(l => l.Line.Chapter).ThenBy(l => l.First)
            .ThenBy(l => string.Join('|', l.Line.State, l.Line.Kind, l.Line.Speaker, l.Line.Words, l.Line.Name, l.Line.Confidence, l.Line.Reason, l.Line.FinalSpeaker),
                StringComparer.Ordinal)
            .Select(l => l.Line)
            .ToList();

        return new SpeakerTagSeedData(tags, ordered, speakers);

        static (int LxxRefId, int Position, short Occurrence) Address(string value)
        {
            var parts = value.Split('.');
            return (int.Parse(parts[0]), int.Parse(parts[1]), short.Parse(parts[2]));
        }
    }

    private sealed class StepWord
    {
        public int Id { get; init; }
        public int LxxRefId { get; init; }
        public int Position { get; init; }
        public short Occurrence { get; init; }
        public string Text { get; init; } = string.Empty;
    }

    private static async Task<List<StepWord>> StepWordsAsync(IDbConnection connection, IDbTransaction? transaction, IEnumerable<int> lxxRefIds, CancellationToken token)
    {
        // "Occurrence" as in the chapter queries: the place among the words with the same reference and position, in id order
        const string sql = """
                           SELECT w."Id"
                                , w."LxxRefId"
                                , w."PositionInVerse" "Position"
                                , (row_number() OVER (PARTITION BY w."LxxRefId", w."PositionInVerse" ORDER BY w."Id") - 1)::int2 "Occurrence"
                                , w."Greek" "Text"
                           FROM "unshackled-word"."StepGreekWords" w
                           WHERE w."LxxRefId" = ANY(@Greek)
                           UNION ALL
                           SELECT w."Id"
                                , w."LxxRefId"
                                , w."PositionInVerse"
                                , (row_number() OVER (PARTITION BY w."LxxRefId", w."PositionInVerse" ORDER BY w."Id") - 1)::int2
                                , w."Hebrew"
                           FROM "unshackled-word"."StepHebrewWords" w
                           WHERE w."LxxRefId" = ANY(@Hebrew)
                           """;

        var ids = lxxRefIds.Distinct().ToList();

        return ids.Count == 0
            ? []
            : (await connection.QueryAsync<StepWord>(new CommandDefinition(sql,
                new { Greek = ids.Where(i => i >= 40_000_000).ToArray(), Hebrew = ids.Where(i => i < 40_000_000).ToArray() }, transaction,
                cancellationToken: token))).ToList();
    }

    // ---- import ------------------------------------------------------------------------------------------------------------------

    private sealed class LocalTag
    {
        public int LxxRefId { get; init; }
        public int Position { get; init; }
        public short Occurrence { get; init; }
        public string Status { get; init; } = string.Empty;
        public int? SpeakerId { get; init; }
        public string WordHash { get; init; } = string.Empty;
        public string Source { get; init; } = string.Empty;
        public int? UpdatedByUserId { get; init; }
        public (int, int, short) Key => (LxxRefId, Position, Occurrence);
    }

    private sealed class LocalItem
    {
        public int Id { get; init; }
        public int BibleBookId { get; init; }
        public int Chapter { get; init; }
        public string Kind { get; init; } = string.Empty;
        public int? SpeakerId { get; init; }
        public string? Name { get; init; }
        public string? Confidence { get; init; }
        public string? Reason { get; init; }
        public string? State { get; set; }
        public int? FinalSpeakerId { get; set; }
        public int? DecidedByUserId { get; init; }
        public string Words { get; init; } = string.Empty;
    }

    private sealed record ItemKey(int BibleBookId, int Chapter, string Words, string Kind, int? SpeakerId, string Name, string Confidence, string Reason);

    /// <summary>A file line with its keys resolved.</summary>
    private sealed record FileItem(SpeakerRunItemSeedLine Line, List<SpeakerSeedWord> Words, int? SpeakerId, int? FinalSpeakerId)
    {
        public string Addresses => string.Join(' ', Words.Select(w => FormattableString.Invariant($"{w.LxxRefId}.{w.Position}.{w.Occurrence}")));
        public string? State => Line.State.Length == 0 ? null : Line.State;
        public ItemKey Key => new(Line.BibleBookId, Line.Chapter, Addresses, Line.Kind, SpeakerId, Line.Name, Line.Confidence, Line.Reason);
    }

    /// <summary>
    /// Validates the files completely, then applies them on the given transaction. A second import of the same files changes nothing. Returns a skipped
    /// report when the files have rows but the speaker list or, for items, the downloaded source is not imported yet.
    /// </summary>
    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, SpeakerTagSeedData data,
        CancellationToken token = default)
    {
        SpeakerTagSeedFiles.Validate(data);

        CommandDefinition Command(string sql, object? parameters = null) => new(sql, parameters, transaction, cancellationToken: token);

        if (!data.IsEmpty)
        {
            var (hasSpeakers, hasSource) = await connection.QuerySingleAsync<(bool, bool)>(Command("""
                SELECT EXISTS (SELECT 1 FROM "unshackled-word"."Speakers" WHERE NOT "AppCreated")
                     , EXISTS (SELECT 1 FROM "unshackled-word"."SpeakerSourceWords")
                """));
            if (!hasSpeakers || (data.Items.Count > 0 && !hasSource))
            {
                return SeedStepReport.Skip(Kind, "import", SeedSkipReason.SpeakersMissing);
            }
        }

        var skipped = new List<string>();
        var stepWords = (await StepWordsAsync(connection, transaction,
                data.Tags.Select(t => t.LxxRefId).Concat(data.Items.SelectMany(i => SpeakerTagSeedFiles.ParseWords(i.Words)!.Select(w => w.LxxRefId))), token))
            .ToDictionary(w => (w.LxxRefId, w.Position, w.Occurrence));
        var readerChapters = await LockAsync(connection, transaction, data, token);

        var speakersInserted = await ImportSpeakersAsync(connection, transaction, data.AppSpeakers, token);
        var (speakers, speakerKeys) = (speakersInserted.Count, speakersInserted.Ids);

        bool Anchored(int lxxRefId, int position, short occurrence, string hash) =>
            stepWords.TryGetValue((lxxRefId, position, occurrence), out var word) && SourceKey.Hash(word.Text) == hash;

        int? Resolve(string key, out bool known)
        {
            known = true;
            if (key.Length == 0)
            {
                return null;
            }

            known = speakerKeys.TryGetValue(key, out var id);
            return known ? id : null;
        }

        var refIds = stepWords.Keys.Select(k => k.LxxRefId).Distinct().ToArray();
        var local = (await connection.QueryAsync<LocalTag>(Command("""
            SELECT "LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source", "UpdatedByUserId"
            FROM "unshackled-word"."SpeakerWordTags"
            WHERE "LxxRefId" = ANY(@Ids)
            """, new { Ids = refIds }))).ToList();
        var confirmed = local.Where(t => t.Status == "confirmed").ToDictionary(t => t.Key);
        var proposed = local.Where(t => t.Status == "proposed").ToDictionary(t => t.Key);
        var removedHere = await RemovedHereAsync(connection, transaction, token);

        // ---- confirmed tags
        int inserted = 0, updated = 0, unchanged = 0, kept = 0;
        var decidedHere = new HashSet<(int, int, short)>(removedHere.Where(k => !confirmed.ContainsKey(k)));
        var changes = new List<(int BibleBookId, int Chapter, SpeakerTagChange Change)>();
        var seedConfirmed = new HashSet<(int, int, short)>();
        foreach (var line in data.Tags.Where(t => t.Status == "confirmed"))
        {
            var key = (line.LxxRefId, line.Position, line.Occurrence);
            var speakerId = Resolve(line.Speaker, out var known);
            if (!known || !Anchored(line.LxxRefId, line.Position, line.Occurrence, line.WordHash))
            {
                skipped.Add(Describe(line, known ? "word gone or changed" : $"unknown speaker '{line.Speaker}'"));
                continue;
            }

            seedConfirmed.Add(key);
            var current = confirmed.GetValueOrDefault(key);
            SpeakerTagValue? before = null;
            if (current is null)
            {
                if (removedHere.Contains(key))
                {
                    kept++;
                    continue;
                }

                inserted++;
            }
            else if (current.SpeakerId == speakerId && current.WordHash == line.WordHash)
            {
                unchanged++;
                continue;
            }
            else if (current.UpdatedByUserId is not null || (current.Source == "human" && line.Source == "ai"))
            {
                kept++;
                decidedHere.Add(key);
                continue;
            }
            else
            {
                updated++;
                before = new SpeakerTagValue(current.SpeakerId, current.WordHash, current.Source);
            }

            var (book, chapter) = readerChapters[line.LxxRefId];
            changes.Add((book, chapter, new SpeakerTagChange(stepWords[key].Id, line.LxxRefId, line.Position, line.Occurrence, before,
                new SpeakerTagValue(speakerId, line.WordHash, line.Source))));
        }

        // a tag made here that the files do not have stands against proposals too
        decidedHere.UnionWith(confirmed.Values.Where(t => t.UpdatedByUserId is not null && !seedConfirmed.Contains(t.Key)).Select(t => t.Key));

        foreach (var chapter in changes.GroupBy(c => (c.BibleBookId, c.Chapter)).OrderBy(g => g.Key.BibleBookId).ThenBy(g => g.Key.Chapter))
        {
            var list = chapter.Select(c => c.Change).ToList();
            await SpeakerTagRepository.ApplyAsync(connection, transaction,
                new SpeakerTagWrite(chapter.Key.BibleBookId <= 39, chapter.Key.BibleBookId, chapter.Key.Chapter, null, ImportAction),
                list.Select(c => c.StepWordId).ToList(), _ => list, token);
        }

        // ---- items
        var fileItems = new List<FileItem>();
        foreach (var line in data.Items)
        {
            var words = SpeakerTagSeedFiles.ParseWords(line.Words)!;
            var speakerId = Resolve(line.Speaker, out var known);
            var finalId = Resolve(line.FinalSpeaker, out var knownFinal);
            if (!known || !knownFinal || !words.All(w => Anchored(w.LxxRefId, w.Position, w.Occurrence, w.WordHash)))
            {
                skipped.Add(Describe(line, known && knownFinal ? "word gone or changed" : "unknown speaker"));
                continue;
            }

            fileItems.Add(new FileItem(line, words, speakerId, finalId));
        }

        var items = await ImportItemsAsync(connection, transaction, fileItems, stepWords, decidedHere, skipped, token);

        // ---- proposed rows: they live with their pending item
        int proposalsInserted = 0, proposalsKept = 0;
        var newRows = new List<object>();
        foreach (var line in data.Tags.Where(t => t.Status == "proposed"))
        {
            var key = (line.LxxRefId, line.Position, line.Occurrence);
            var speakerId = Resolve(line.Speaker, out var known);
            if (!known || !Anchored(line.LxxRefId, line.Position, line.Occurrence, line.WordHash))
            {
                skipped.Add(Describe(line, known ? "word gone or changed" : $"unknown speaker '{line.Speaker}'"));
            }
            else if (proposed.TryGetValue(key, out var current))
            {
                if (current.SpeakerId != speakerId || current.WordHash != line.WordHash)
                {
                    proposalsKept++;
                }
            }
            else if (items.Pending.Contains(key))
            {
                proposalsInserted++;
                newRows.Add(new { line.LxxRefId, line.Position, line.Occurrence, SpeakerId = speakerId, line.WordHash, line.Source });
            }
            else
            {
                proposalsKept++;
            }
        }

        await connection.ExecuteAsync(Command("""
            INSERT INTO "unshackled-word"."SpeakerWordTags" ("LxxRefId", "Position", "Occurrence", "Status", "SpeakerId", "WordHash", "Source")
            VALUES (@LxxRefId, @Position, @Occurrence, 'proposed', @SpeakerId, @WordHash, @Source)
            """, newRows));

        var report = new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(SpeakersInserted, speakers)
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, unchanged)
            .WithCount(Kept, kept)
            .WithCount(ProposalsInserted, proposalsInserted)
            .WithCount(ProposalsKept, proposalsKept)
            .WithCount(ItemsInserted, items.Inserted)
            .WithCount(ItemsUpdated, items.Updated)
            .WithCount(ItemsUnchanged, items.Unchanged)
            .WithCount(ItemsKept, items.Kept)
            .WithCount(Skipped, skipped.Count);

        return skipped.Count > 0 ? report.AddList(SkippedList, skipped, s => s) : report;
    }

    private static string Describe(SpeakerTagSeedLine line, string problem) =>
        FormattableString.Invariant($"tags.csv {line.LxxRefId}.{line.Position}.{line.Occurrence} {line.Status}: {problem}");

    private static string Describe(SpeakerRunItemSeedLine line, string problem) =>
        FormattableString.Invariant($"run-items.csv {line.BibleBookId} {line.Chapter} {line.Words.Split(' ')[0]}: {problem}");

    /// <summary>
    /// Takes the locks of all chapters the files touch, in Bible order, and returns the reader chapter of each STEP verse (its own chapter where the reader
    /// does not show it).
    /// </summary>
    private static async Task<Dictionary<int, (int Book, int Chapter)>> LockAsync(IDbConnection connection, IDbTransaction transaction, SpeakerTagSeedData data,
        CancellationToken token)
    {
        var refIds = data.Tags.Select(t => t.LxxRefId).Distinct().ToArray();
        var verses = refIds.Length == 0
            ? []
            : (await connection.QueryAsync<(int StepRef, int HebRefId)>(new CommandDefinition($"""
                WITH wanted AS (SELECT unnest(@Ids) "LxxRefId")
                   , {SpeakerOpenRepository.ReaderVerses}
                SELECT "StepRef", "HebRefId"
                FROM reader
                """, new { Ids = refIds }, transaction, cancellationToken: token))).ToDictionary(v => v.StepRef, v => (v.HebRefId / 1_000_000, v.HebRefId / 1000 % 1000));

        foreach (var id in refIds)
        {
            verses.TryAdd(id, (id / 1_000_000, id / 1000 % 1000));
        }

        foreach (var (book, chapter) in verses.Values.Concat(data.Items.Select(i => (i.BibleBookId, i.Chapter))).Distinct().Order())
        {
            await SpeakerTagRepository.LockChapterAsync(connection, transaction, book, chapter, token);
        }

        return verses;
    }

    private sealed class LocalSpeaker
    {
        public int Id { get; init; }
        public string Key { get; init; } = string.Empty;
        public string NameDe { get; init; } = string.Empty;
        public string NameEn { get; init; } = string.Empty;
        public int? ColorRank { get; set; }
        public bool AppCreated { get; init; }
    }

    /// <summary>
    /// Creates the app speakers that are missing (same key, or else the same two names, counts as present). A new one keeps its colour rank; a speaker of
    /// the files that holds it gets the next free one (03-import-and-model.md), one created here keeps it. Returns the id of every key, those of the files
    /// included.
    /// </summary>
    private static async Task<(int Count, Dictionary<string, int> Ids)> ImportSpeakersAsync(IDbConnection connection, IDbTransaction transaction,
        IReadOnlyList<SpeakerSeedLine> lines, CancellationToken token)
    {
        if (lines.Count > 0)
        {
            await SpeakerTagRepository.LockSpeakersAsync(connection, transaction, token);
        }

        var local = (await connection.QueryAsync<LocalSpeaker>(new CommandDefinition("""
            SELECT "Id", "Key", "NameDe", "NameEn", "ColorRank", "AppCreated"
            FROM "unshackled-word"."Speakers"
            """, null, transaction, cancellationToken: token))).ToList();
        var ids = local.ToDictionary(s => s.Key, s => s.Id, StringComparer.Ordinal);
        var count = 0;

        foreach (var line in lines)
        {
            if (ids.ContainsKey(line.Key))
            {
                continue;
            }

            var same = local.FirstOrDefault(s => string.Equals(s.NameDe, line.NameDe, StringComparison.OrdinalIgnoreCase)
                                                 && string.Equals(s.NameEn, line.NameEn, StringComparison.OrdinalIgnoreCase));
            if (same is not null)
            {
                ids[line.Key] = same.Id;
                continue;
            }

            var free = Math.Max(local.Max(s => s.ColorRank) ?? -1, lines.Max(s => s.ColorRank) ?? -1) + 1;
            var rank = line.ColorRank ?? free;
            var holder = local.FirstOrDefault(s => s.ColorRank == rank);
            if (holder is { AppCreated: true })
            {
                rank = free;
            }
            else if (holder is not null)
            {
                holder.ColorRank = free;
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE "unshackled-word"."Speakers"
                    SET "ColorRank" = @ColorRank
                    WHERE "Id" = @Id
                    """, new { holder.Id, holder.ColorRank }, transaction, cancellationToken: token));
            }

            var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                INSERT INTO "unshackled-word"."Speakers" ("Key", "NameDe", "NameEn", "ColorRank", "AppCreated")
                VALUES (@Key, @NameDe, @NameEn, @Rank, true)
                RETURNING "Id"
                """, new { line.Key, line.NameDe, line.NameEn, Rank = rank }, transaction, cancellationToken: token));
            local.Add(new LocalSpeaker { Id = id, Key = line.Key, NameDe = line.NameDe, NameEn = line.NameEn, ColorRank = rank, AppCreated = true });
            ids[line.Key] = id;
            count++;
        }

        return (count, ids);
    }

    /// <summary>Words whose own tag a person removed here: the newest audit entry of a user that names the word had it before and not after.</summary>
    private static async Task<HashSet<(int, int, short)>> RemovedHereAsync(IDbConnection connection, IDbTransaction transaction, CancellationToken token)
    {
        const string sql = """
                           WITH words AS (SELECT a."Id", w."lxxRefId" "LxxRefId", w."position" "Position", w."occurrence" "Occurrence", v."After"
                                          FROM "unshackled-word"."SpeakerTagAudit" a
                                              CROSS JOIN LATERAL (VALUES (CASE WHEN jsonb_typeof(a."Before") = 'array' THEN a."Before" END, FALSE)
                                                                         , (CASE WHEN jsonb_typeof(a."After") = 'array' THEN a."After" END, TRUE)) v("Words", "After")
                                              CROSS JOIN LATERAL jsonb_to_recordset(v."Words") w("lxxRefId" int4, "position" int4, "occurrence" int2)
                                          WHERE a."UserId" IS NOT NULL)
                              , newest AS (SELECT DISTINCT ON ("LxxRefId", "Position", "Occurrence") "LxxRefId", "Position", "Occurrence", "After"
                                           FROM words
                                           ORDER BY "LxxRefId", "Position", "Occurrence", "Id" DESC, "After" DESC)
                           SELECT "LxxRefId", "Position", "Occurrence"
                           FROM newest
                           WHERE NOT "After"
                           """;

        return (await connection.QueryAsync<(int, int, short)>(new CommandDefinition(sql, null, transaction, cancellationToken: token))).ToHashSet();
    }

    private sealed record ItemResult(int Inserted, int Updated, int Unchanged, int Kept, HashSet<(int, int, short)> Pending);

    /// <summary>
    /// An item with the same words, answer and reason is the same item. A pending one takes the decision of the files; a decided one stays. A new pending
    /// item is left out where this database has a pending or decided answer of its own, or a tag decided here, for one of its words.
    /// </summary>
    private static async Task<ItemResult> ImportItemsAsync(IDbConnection connection, IDbTransaction transaction, List<FileItem> fileItems,
        Dictionary<(int, int, short), StepWord> stepWords, HashSet<(int, int, short)> decidedHere, List<string> skipped, CancellationToken token)
    {
        CommandDefinition Command(string sql, object? parameters) => new(sql, parameters, transaction, cancellationToken: token);

        var books = fileItems.Select(i => i.Line.BibleBookId).Distinct().ToArray();
        var local = books.Length == 0
            ? []
            : (await connection.QueryAsync<LocalItem>(Command("""
                SELECT i."Id", i."BibleBookId", i."Chapter", i."Kind", i."SpeakerId", i."Name", i."Confidence", i."Reason", i."State", i."FinalSpeakerId"
                     , i."DecidedByUserId"
                     , (SELECT string_agg(concat_ws('.', w.value ->> 'lxxRefId', w.value ->> 'position', w.value ->> 'occurrence'), ' ' ORDER BY w.ordinality)
                        FROM jsonb_array_elements(i."Words") WITH ORDINALITY w) "Words"
                FROM "unshackled-word"."SpeakerRunItems" i
                WHERE i."BibleBookId" = ANY(@Books)
                ORDER BY i."Id"
                """, new { Books = books }))).ToList();

        static IEnumerable<(int, int, short)> Keys(string words) => words.Split(' ')
            .Select(w => w.Split('.'))
            .Select(p => (int.Parse(p[0]), int.Parse(p[1]), short.Parse(p[2])));

        var answeredHere = local.Where(i => i.State == "pending" || i.DecidedByUserId is not null).SelectMany(i => Keys(i.Words)).ToHashSet();
        var byKey = local.GroupBy(i => new ItemKey(i.BibleBookId, i.Chapter, i.Words, i.Kind, i.SpeakerId, i.Name ?? string.Empty, i.Confidence ?? string.Empty,
            i.Reason ?? string.Empty)).ToDictionary(g => g.Key, g => g.ToList());

        int updated = 0, unchanged = 0, kept = 0;
        var pending = new HashSet<(int, int, short)>();
        var unmatched = new List<FileItem>();

        // equal states first, so that a second import pairs every line with the row it made
        var rest = new List<FileItem>();
        foreach (var item in fileItems)
        {
            var same = byKey.GetValueOrDefault(item.Key);
            var match = same?.FirstOrDefault(i => i.State == item.State && i.FinalSpeakerId == item.FinalSpeakerId);
            if (match is null)
            {
                rest.Add(item);
                continue;
            }

            same!.Remove(match);
            unchanged++;
            if (item.State == "pending")
            {
                pending.UnionWith(item.Words.Select(w => w.Key));
            }
        }

        foreach (var item in rest)
        {
            var same = byKey.GetValueOrDefault(item.Key);
            if (same is not { Count: > 0 })
            {
                unmatched.Add(item);
                continue;
            }

            var match = same[0];
            same.RemoveAt(0);
            if (match.State != "pending" || item.State == "pending")
            {
                kept++;
                continue;
            }

            updated++;
            var words = item.Words.Select(w => new { w.LxxRefId, w.Position, w.Occurrence }).ToList();
            await connection.ExecuteAsync(Command("""
                DELETE FROM "unshackled-word"."SpeakerWordTags"
                WHERE "LxxRefId" = @LxxRefId AND "Position" = @Position AND "Occurrence" = @Occurrence AND "Status" = 'proposed'
                """, words));
            await connection.ExecuteAsync(Command("""
                UPDATE "unshackled-word"."SpeakerRunItems"
                SET "State" = @State
                  , "FinalSpeakerId" = @FinalSpeakerId
                  , "DecidedAt" = now()
                WHERE "Id" = @Id
                """, new { match.Id, item.State, item.FinalSpeakerId }));
        }

        var inserts = new List<FileItem>();
        foreach (var item in unmatched)
        {
            if (item.State == "pending" && item.Words.Any(w => answeredHere.Contains(w.Key) || decidedHere.Contains(w.Key)))
            {
                kept++;
                continue;
            }

            inserts.Add(item);
        }

        var inserted = 0;
        foreach (var chapter in inserts.GroupBy(i => (i.Line.BibleBookId, i.Line.Chapter)).OrderBy(g => g.Key.BibleBookId).ThenBy(g => g.Key.Chapter))
        {
            var hebrew = chapter.Key.BibleBookId <= 39;
            var originals = (await connection.QueryAsync<ChapterOriginalWordRow>(Command(
                    hebrew ? VerseMappingSql.HebrewWordsOfChapter : VerseMappingSql.GreekWordsOfChapter,
                    new { chapter.Key.BibleBookId, chapter.Key.Chapter })))
                .OrderBy(o => o.HebRefId).ThenBy(o => o.Position).ThenBy(o => o.Id)
                .ToList();
            var inChapter = originals.Select(o => o.Id).ToHashSet();
            var values = (await SpeakerTagRepository.ReadValuesAsync(connection, transaction, hebrew, inChapter, token))
                // without the own tags: what the word showed when the answer was stored, so a tag set since makes the item stale
                .ToDictionary(v => v.StepWordId, v => v with { HasTag = false, TagSpeakerId = null, TagWordHash = null, TagSource = null });

            foreach (var item in chapter)
            {
                var ids = item.Words.Select(w => stepWords[w.Key].Id).ToList();
                if (!ids.All(id => inChapter.Contains(id) && values.ContainsKey(id)))
                {
                    skipped.Add(Describe(item.Line, "word not in the chapter"));
                    continue;
                }

                var range = ids.Select(id => values[id]).ToList();
                var proposal = item.State is not null;
                var snapshot = SpeakerProposalRules.Snapshot(originals.DistinctBy(o => o.Id).ToList(), range,
                    proposal ? SpeakerTagRules.Set(range, item.SpeakerId) : []);

                await connection.ExecuteAsync(Command("""
                    INSERT INTO "unshackled-word"."SpeakerRunItems"
                        ("BibleBookId", "Chapter", "FirstVerse", "Kind", "SpeakerId", "Name", "Confidence", "Reason", "Words", "BaseHash", "State", "FinalSpeakerId", "DecidedAt")
                    VALUES (@BibleBookId, @Chapter, @FirstVerse, @Kind, @SpeakerId, @Name, @Confidence, @Reason, @Words::jsonb, @BaseHash, @State, @FinalSpeakerId,
                            CASE WHEN @State IN ('accepted', 'changed', 'rejected') THEN now() END)
                    """, new
                {
                    item.Line.BibleBookId, item.Line.Chapter, FirstVerse = snapshot[0].Verse, item.Line.Kind, item.SpeakerId,
                    Name = item.Line.Name.Length == 0 ? null : item.Line.Name,
                    Confidence = item.Line.Confidence.Length == 0 ? null : item.Line.Confidence,
                    Reason = item.Line.Reason.Length == 0 ? null : item.Line.Reason,
                    Words = JsonSerializer.Serialize(snapshot, Json), BaseHash = SpeakerProposalRules.BaseHash(range), item.State, item.FinalSpeakerId,
                }));
                inserted++;
                if (item.State == "pending")
                {
                    pending.UnionWith(item.Words.Select(w => w.Key));
                }
            }
        }

        return new ItemResult(inserted, updated, unchanged, kept, pending);
    }
}
