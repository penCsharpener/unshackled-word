using System.Data;
using Dapper;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.ColorLayers;

namespace UnshackledWord.Infrastructure.Seed.ColorLayers;

/// <summary>
/// Reads and applies the seed of the colour layers (roadmap 0044.11, docs/roadmaps/0044-color-coding/05-api-and-seed.md). The export never reads creator,
/// times, the reason of hiding or database ids. Import rules: a layer with a local creator is never touched, a layer without creator is replaced as a whole,
/// layers the files lack stay. Every method runs on a given connection so the database tests can roll back.
/// </summary>
public static class ColorLayerSeed
{
    public const string Kind = "color-layers";

    public const string LayersCount = "layers";
    public const string StylesCount = "styles";
    public const string SpansCount = "spans";
    public const string BulkTagsCount = "bulkTags";
    public const string GroupsCount = "groups";

    public const string Inserted = "inserted";
    public const string Updated = "updated";
    public const string Unchanged = "unchanged";

    /// <summary>Layers of the files that a user of this installation created here.</summary>
    public const string Conflicts = "conflicts";

    /// <summary>Words, corrections and exceptions that are gone or changed here, and reader tags without any word left.</summary>
    public const string Skipped = "skipped";

    public const string ConflictList = "conflictLayers";
    public const string GroupConflictList = "conflictGroups";
    public const string SkippedList = "skippedRows";

    // ---- export ------------------------------------------------------------------------------------------------------------------

    private const string PickedSql = """
                                     SELECT l."Id"
                                     FROM "unshackled-word"."ColorLayers" l
                                     WHERE 1=1
                                         AND l."InSeed"
                                         AND l."HiddenAt" IS NULL
                                     """;

    // the number of a style is its place in the legend
    private const string NumberedStyles = """
                                          WITH styles AS (SELECT st.*
                                                               , l."SeedKey"::text "Layer"
                                                               , row_number() OVER (PARTITION BY st."LayerId" ORDER BY st."SortOrder", st."Id")::int4 "Style"
                                                          FROM "unshackled-word"."ColorStyles" st
                                                              JOIN "unshackled-word"."ColorLayers" l ON l."Id" = st."LayerId"
                                                          WHERE 1=1
                                                              AND st."LayerId" = ANY(@Ids))
                                          """;

    private const string LayersSql = """
                                     SELECT l."SeedKey"::text "SeedKey"
                                          , l."Name"
                                          , COALESCE(l."Description", '') "Description"
                                     FROM "unshackled-word"."ColorLayers" l
                                     WHERE 1=1
                                         AND l."Id" = ANY(@Ids)
                                     ORDER BY l."SeedKey"::text COLLATE "C"
                                     """;

    private const string StylesSql = $"""
                                      {NumberedStyles}
                                      SELECT st."Layer"
                                           , st."Style"
                                           , st."Name"
                                           , st."Background"
                                           , st."Brackets"
                                           , st."Quotes"
                                           , st."QuotesDouble"
                                           , st."Underline"
                                           , st."DottedUnderline"
                                           , st."Box"
                                           , st."Circle"
                                           , st."MarginLine"
                                           , st."Bold"
                                           , st."Italic"
                                      FROM styles st
                                      ORDER BY st."Layer" COLLATE "C", st."Style"
                                      """;

    private const string SpansSql = $"""
                                     {NumberedStyles}
                                     SELECT st."Layer"
                                          , st."Style"
                                          , s."BibleBookId" "Book"
                                          , s."Chapter"
                                          , COALESCE((SELECT string_agg(concat_ws('.', w."LxxRefId", w."Position", w."Occurrence", w."WordHash"), ' '
                                                                        ORDER BY w."LxxRefId", w."Position", w."Occurrence")
                                                      FROM "unshackled-word"."ColorSpanWords" w
                                                      WHERE w."SpanId" = s."Id"), '') "Words"
                                          , COALESCE((SELECT string_agg(CASE WHEN g."Added" THEN '+' ELSE '-' END || concat_ws('.', g."HebRefId", g."PositionInVerse", g."WordHash"), ' '
                                                                        ORDER BY g."HebRefId", g."PositionInVerse")
                                                      FROM "unshackled-word"."ColorSpanGerman" g
                                                      WHERE g."SpanId" = s."Id"), '') "German"
                                     FROM "unshackled-word"."ColorSpans" s
                                         JOIN styles st ON st."Id" = s."StyleId"
                                     ORDER BY st."Layer" COLLATE "C", s."BibleBookId", s."Chapter", s."Id"
                                     """;

    private const string BulkTagsSql = $"""
                                        {NumberedStyles}
                                        SELECT st."Layer"
                                             , st."Style"
                                             , array_to_string(ARRAY(SELECT c FROM unnest(b."WordClasses") c ORDER BY c COLLATE "C"), ' ') "Classes"
                                             , COALESCE((SELECT string_agg(k."StrongsKey", ' ' ORDER BY k."StrongsKey" COLLATE "C")
                                                         FROM "unshackled-word"."ColorBulkTagKeys" k
                                                         WHERE k."BulkTagId" = b."Id" AND NOT k."Excluded"), '') "Keys"
                                             , COALESCE((SELECT string_agg(k."StrongsKey", ' ' ORDER BY k."StrongsKey" COLLATE "C")
                                                         FROM "unshackled-word"."ColorBulkTagKeys" k
                                                         WHERE k."BulkTagId" = b."Id" AND k."Excluded"), '') "ExcludedKeys"
                                             , COALESCE((SELECT string_agg(wg."SeedKey"::text, ' ' ORDER BY wg."SeedKey"::text COLLATE "C")
                                                         FROM "unshackled-word"."ColorBulkTagGroups" bg
                                                             JOIN "unshackled-word"."ColorWordGroups" wg ON wg."Id" = bg."GroupId"
                                                         WHERE bg."BulkTagId" = b."Id"), '') "Groups"
                                             , COALESCE((SELECT string_agg(concat_ws('.', e."LxxRefId", e."Position", e."Occurrence", e."WordHash"), ' '
                                                                           ORDER BY e."LxxRefId", e."Position", e."Occurrence")
                                                         FROM "unshackled-word"."ColorBulkTagExceptions" e
                                                         WHERE e."BulkTagId" = b."Id"), '') "Exceptions"
                                        FROM "unshackled-word"."ColorBulkTags" b
                                            JOIN styles st ON st."Id" = b."StyleId"
                                        ORDER BY st."Layer" COLLATE "C", b."SortOrder", b."Id"
                                        """;

    // every group: the library is kept by the maintainers, whether a picked layer uses a group or not
    private const string GroupsSql = """
                                     SELECT g."SeedKey"::text "SeedKey"
                                          , g."Name"
                                          , COALESCE(g."Description", '') "Description"
                                          , COALESCE((SELECT string_agg(k."StrongsKey", ' ' ORDER BY k."StrongsKey" COLLATE "C")
                                                      FROM "unshackled-word"."ColorWordGroupKeys" k
                                                      WHERE k."GroupId" = g."Id"), '') "Keys"
                                     FROM "unshackled-word"."ColorWordGroups" g
                                     ORDER BY g."SeedKey"::text COLLATE "C"
                                     """;

    /// <summary>The lines of the files in their fixed order: the layers picked by a maintainer that are not hidden, and all word groups.</summary>
    public static async Task<ColorLayerSeedData> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default) =>
        await ReadAsync(connection, transaction,
            (await connection.QueryAsync<int>(new CommandDefinition(PickedSql, null, transaction, cancellationToken: token))).ToArray(), token);

    private static async Task<ColorLayerSeedData> ReadAsync(IDbConnection connection, IDbTransaction? transaction, int[] layerIds, CancellationToken token)
    {
        async Task<List<T>> Query<T>(string sql) =>
            (await connection.QueryAsync<T>(new CommandDefinition(sql, new { Ids = layerIds }, transaction, cancellationToken: token))).AsList();

        var layers = await Query<ColorLayerSeedLine>(LayersSql);
        foreach (var layer in layers)
        {
            layer.Description = layer.Description.ReplaceLineEndings("\n");
        }

        var groups = await Query<ColorGroupSeedLine>(GroupsSql);
        foreach (var group in groups)
        {
            group.Description = group.Description.ReplaceLineEndings("\n");
        }

        return new ColorLayerSeedData(layers, await Query<ColorStyleSeedLine>(StylesSql), await Query<ColorSpanSeedLine>(SpansSql),
            await Query<ColorBulkTagSeedLine>(BulkTagsSql)) { Groups = groups };
    }

    // ---- import ------------------------------------------------------------------------------------------------------------------

    private sealed class LocalLayer
    {
        public int Id { get; init; }
        public string SeedKey { get; init; } = string.Empty;
        public int? CreatorUserId { get; init; }
    }

    /// <summary>
    /// Validates the files completely, then applies them on the given transaction. A second import of the same files changes nothing. Returns a skipped
    /// report when the files hold layers but the STEP or the Elberfelder text is not imported yet, because every word would count as gone.
    /// </summary>
    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, ColorLayerSeedData data,
        CancellationToken token = default)
    {
        ColorLayerSeedFiles.Validate(data);

        CommandDefinition Command(string sql, object? parameters = null) => new(sql, parameters, transaction, cancellationToken: token);

        if (data.Layers.Count > 0 && !await connection.ExecuteScalarAsync<bool>(Command("""
            SELECT EXISTS (SELECT 1 FROM "unshackled-word"."StepGreekWords")
               AND EXISTS (SELECT 1 FROM "unshackled-word"."StepHebrewWords")
               AND EXISTS (SELECT 1 FROM "unshackled-word"."Elb1871Words")
            """)))
        {
            return SeedStepReport.Skip(Kind, "import", SeedSkipReason.NoWords);
        }

        // before the rules that name them
        var groups = await ImportGroupsAsync(connection, transaction, data.Groups, token);

        var local = (await connection.QueryAsync<LocalLayer>(Command("""
            SELECT l."Id"
                 , l."SeedKey"::text "SeedKey"
                 , l."CreatorUserId"
            FROM "unshackled-word"."ColorLayers" l
            WHERE 1=1
                AND l."SeedKey"::text = ANY(@Keys)
            ORDER BY l."Id"
            FOR UPDATE
            """, new { Keys = data.Layers.Select(l => l.SeedKey).ToArray() }))).ToDictionary(l => l.SeedKey);

        var conflicts = data.Layers.Where(l => local.GetValueOrDefault(l.SeedKey)?.CreatorUserId is not null).ToList();
        var layers = data.Layers.Except(conflicts).ToList();
        var skipped = new List<string>();
        var wanted = await WithoutLostWordsAsync(connection, transaction, data, layers.Select(l => l.SeedKey).ToHashSet(StringComparer.Ordinal), skipped, token);
        var current = Contents(await ReadAsync(connection, transaction, local.Values.Where(l => l.CreatorUserId is null).Select(l => l.Id).ToArray(), token));

        int inserted = 0, updated = 0, unchanged = 0;
        foreach (var (key, content) in Contents(wanted))
        {
            var layer = content.Layers[0];
            var parameters = new { local.GetValueOrDefault(key)?.Id, Key = key, layer.Name, Description = layer.Description.Length == 0 ? null : layer.Description };
            int layerId;
            if (!local.TryGetValue(key, out var existing))
            {
                // picked at once, so that the next export of this installation keeps the layer in the files
                layerId = await connection.QuerySingleAsync<int>(Command("""
                    INSERT INTO "unshackled-word"."ColorLayers" ("SeedKey", "Name", "Description", "Cc0ConfirmedAt", "InSeed")
                    VALUES (@Key::uuid, @Name, @Description, now(), true)
                    RETURNING "Id"
                    """, parameters));
                inserted++;
            }
            else if (Same(content, current[key]))
            {
                unchanged++;
                continue;
            }
            else
            {
                // the row stays: readers have its id switched on, and hiding it or taking it out of the seed was decided here
                layerId = existing.Id;
                await connection.ExecuteAsync(Command("""
                    DELETE FROM "unshackled-word"."ColorSpans" s
                    WHERE 1=1
                        AND s."LayerId" = @Id;

                    DELETE FROM "unshackled-word"."ColorBulkTags" b
                    WHERE 1=1
                        AND b."LayerId" = @Id;

                    DELETE FROM "unshackled-word"."ColorStyles" st
                    WHERE 1=1
                        AND st."LayerId" = @Id;

                    UPDATE "unshackled-word"."ColorLayers" l
                    SET "Name" = @Name
                      , "Description" = @Description
                      , "UpdatedAt" = clock_timestamp()
                    WHERE 1=1
                        AND l."Id" = @Id;
                    """, parameters));
                updated++;
            }

            await InsertContentAsync(connection, transaction, layerId, content, token);
        }

        var report = new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, unchanged)
            .WithCount(Conflicts, conflicts.Count)
            .WithCount(Skipped, skipped.Count);
        if (data.Groups.Count > 0)
        {
            report.WithCount(GroupsCount, groups.Written);
        }
        if (groups.Conflicts.Count > 0)
        {
            report.AddList(GroupConflictList, groups.Conflicts, name => name);
        }
        if (conflicts.Count > 0)
        {
            report.AddList(ConflictList, conflicts, l => l.Name);
        }

        return skipped.Count > 0 ? report.AddList(SkippedList, skipped, s => s) : report;
    }

    /// <summary>
    /// Adds new groups and brings imported ones up to date. A group made or changed here (it has a creator) stays as it is;
    /// none is deleted.
    /// </summary>
    private static async Task<(int Written, List<string> Conflicts)> ImportGroupsAsync(IDbConnection connection, IDbTransaction transaction,
        IReadOnlyList<ColorGroupSeedLine> groups, CancellationToken token)
    {
        const string find = """
                            SELECT g."Id"
                                 , g."CreatorUserId"
                                 , g."Name"
                                 , COALESCE(g."Description", '') "Description"
                                 , COALESCE((SELECT string_agg(k."StrongsKey", ' ' ORDER BY k."StrongsKey" COLLATE "C")
                                             FROM "unshackled-word"."ColorWordGroupKeys" k
                                             WHERE k."GroupId" = g."Id"), '') "Keys"
                            FROM "unshackled-word"."ColorWordGroups" g
                            WHERE 1=1
                                AND g."SeedKey" = @SeedKey::uuid
                            FOR UPDATE
                            """;
        const string insert = """
                              INSERT INTO "unshackled-word"."ColorWordGroups" ("SeedKey", "Name", "Description")
                              VALUES (@SeedKey::uuid, @Name, NULLIF(@Description, ''))
                              RETURNING "Id"
                              """;
        const string update = """
                              UPDATE "unshackled-word"."ColorWordGroups"
                              SET "Name" = @Name
                                , "Description" = NULLIF(@Description, '')
                              WHERE 1=1
                                  AND "Id" = @Id;

                              DELETE FROM "unshackled-word"."ColorWordGroupKeys"
                              WHERE 1=1
                                  AND "GroupId" = @Id
                              """;
        const string insertKeys = """
                                  INSERT INTO "unshackled-word"."ColorWordGroupKeys" ("GroupId", "StrongsKey")
                                  SELECT @Id
                                       , k
                                  FROM unnest(@Keys) AS k
                                  """;

        CommandDefinition Command(string sql, object parameters) => new(sql, parameters, transaction, cancellationToken: token);

        var written = 0;
        var conflicts = new List<string>();
        foreach (var line in groups)
        {
            var keys = ColorLayerSeedFiles.List(line.Keys).Order(StringComparer.Ordinal).ToArray();
            var local = await connection.QuerySingleOrDefaultAsync<(int Id, int? CreatorUserId, string Name, string Description, string Keys)?>(
                Command(find, new { line.SeedKey }));
            var same = local is { } l && l.Name == line.Name && l.Description.ReplaceLineEndings("\n") == line.Description && l.Keys == string.Join(' ', keys);
            if (same)
            {
                continue;
            }

            if (local is { CreatorUserId: not null })
            {
                conflicts.Add(line.Name);

                continue;
            }

            int id;
            if (local is { } existing)
            {
                id = existing.Id;
                await connection.ExecuteAsync(Command(update, new { Id = id, line.Name, line.Description }));
            }
            else
            {
                id = await connection.QuerySingleAsync<int>(Command(insert, new { line.SeedKey, line.Name, line.Description }));
            }

            await connection.ExecuteAsync(Command(insertKeys, new { Id = id, Keys = keys }));
            written++;
        }

        return (written, conflicts);
    }

    /// <summary>The data by layer, in the order of <c>layers.csv</c>.</summary>
    private static Dictionary<string, ColorLayerSeedData> Contents(ColorLayerSeedData data)
    {
        var styles = data.Styles.ToLookup(s => s.Layer);
        var spans = data.Spans.ToLookup(s => s.Layer);
        var bulkTags = data.BulkTags.ToLookup(b => b.Layer);

        return data.Layers.ToDictionary(l => l.SeedKey, l => new ColorLayerSeedData([l], styles[l.SeedKey].OrderBy(s => s.Style).ToList(),
            // the files may be edited by hand; within a chapter the order of the lines counts
            spans[l.SeedKey].OrderBy(s => s.Book).ThenBy(s => s.Chapter).ToList(), bulkTags[l.SeedKey].ToList()));
    }

    private static bool Same(ColorLayerSeedData a, ColorLayerSeedData b) =>
        ColorLayerSeedFiles.Serialize(a.Layers).Sha256 == ColorLayerSeedFiles.Serialize(b.Layers).Sha256
        && ColorLayerSeedFiles.Serialize(a.Styles).Sha256 == ColorLayerSeedFiles.Serialize(b.Styles).Sha256
        && ColorLayerSeedFiles.Serialize(a.Spans).Sha256 == ColorLayerSeedFiles.Serialize(b.Spans).Sha256
        && ColorLayerSeedFiles.Serialize(a.BulkTags).Sha256 == ColorLayerSeedFiles.Serialize(b.BulkTags).Sha256;

    /// <summary>The given layers of the files without the words this database does not have, in the form the export writes.</summary>
    private static async Task<ColorLayerSeedData> WithoutLostWordsAsync(IDbConnection connection, IDbTransaction transaction, ColorLayerSeedData data,
        IReadOnlySet<string> layers, List<string> skipped, CancellationToken token)
    {
        var spans = data.Spans.Where(s => layers.Contains(s.Layer))
            .Select(s => (Line: s, Words: ColorLayerSeedFiles.ParseWords(s.Words)!, German: ColorLayerSeedFiles.ParseGerman(s.German)!))
            .ToList();
        var rules = data.BulkTags.Where(b => layers.Contains(b.Layer))
            .Select(b => (Line: b, Exceptions: ColorLayerSeedFiles.ParseWords(b.Exceptions)!))
            .ToList();
        var source = await SourceHashesAsync(connection, transaction, spans.SelectMany(s => s.Words).Concat(rules.SelectMany(r => r.Exceptions)), token);
        var german = (await connection.QueryAsync<ColorGermanTextRow>(new CommandDefinition(ColorRuleSql.GermanWords,
                new { Ids = spans.SelectMany(s => s.German).Select(g => g.HebRefId).Distinct().ToArray() }, transaction, cancellationToken: token)))
            .ToDictionary(g => (g.HebRefId, g.Position), g => SourceKey.Hash(g.Text));

        // sorted as the export sorts them
        string Words(IEnumerable<ColorSeedWord> words, string file, string layer) => string.Join(' ',
            words.Where(w => Keep(source.GetValueOrDefault(w.Key) == w.WordHash, $"{file} {layer} {w}: word gone or changed")).OrderBy(w => w.Key));

        bool Keep(bool known, string problem)
        {
            if (!known)
            {
                skipped.Add(problem);
            }

            return known;
        }

        static string Sorted(string list) => string.Join(' ', ColorLayerSeedFiles.List(list).Order(StringComparer.Ordinal));

        var spanLines = new List<ColorSpanSeedLine>();
        foreach (var (line, words, corrections) in spans)
        {
            var kept = new ColorSpanSeedLine
            {
                Layer = line.Layer, Style = line.Style, Book = line.Book, Chapter = line.Chapter,
                Words = Words(words, "spans.csv", line.Layer),
                German = string.Join(' ', corrections
                    .Where(g => Keep(german.GetValueOrDefault(g.Key) == g.WordHash, $"spans.csv {line.Layer} {g}: word gone or changed"))
                    .OrderBy(g => g.Key)),
            };
            if (Keep(kept.Words.Length > 0, FormattableString.Invariant($"spans.csv {line.Layer} {line.Book} {line.Chapter}: no word of this tag is left")))
            {
                spanLines.Add(kept);
            }
        }

        return new ColorLayerSeedData(
            data.Layers.Where(l => layers.Contains(l.SeedKey)).ToList(),
            data.Styles.Where(s => layers.Contains(s.Layer)).ToList(),
            spanLines,
            rules.Select(r => new ColorBulkTagSeedLine
            {
                Layer = r.Line.Layer, Style = r.Line.Style, Classes = Sorted(r.Line.Classes), Keys = Sorted(r.Line.Keys),
                ExcludedKeys = Sorted(r.Line.ExcludedKeys), Exceptions = Words(r.Exceptions, "bulk-tags.csv", r.Line.Layer),
                Groups = Sorted(r.Line.Groups),
            }).ToList());
    }

    private static async Task<Dictionary<(int, int, short), string>> SourceHashesAsync(IDbConnection connection, IDbTransaction transaction,
        IEnumerable<ColorSeedWord> words, CancellationToken token)
    {
        var hashes = new Dictionary<(int, int, short), string>();
        foreach (var testament in words.Select(w => w.LxxRefId).Distinct().GroupBy(id => id < 40_000_000))
        {
            var rows = await connection.QueryAsync<ColorSourceWordRow>(new CommandDefinition(testament.Key ? ColorRuleSql.HebrewByVerse : ColorRuleSql.GreekByVerse,
                new { Ids = testament.ToArray() }, transaction, cancellationToken: token));
            foreach (var row in rows)
            {
                hashes[(row.LxxRefId, row.Position, row.Occurrence)] = SourceKey.Hash(row.Text);
            }
        }

        return hashes;
    }

    private static async Task InsertContentAsync(IDbConnection connection, IDbTransaction transaction, int layerId, ColorLayerSeedData content, CancellationToken token)
    {
        const string style = """
                             INSERT INTO "unshackled-word"."ColorStyles" ("LayerId", "Name", "SortOrder", "Background", "Brackets", "Quotes", "QuotesDouble", "Underline",
                                                                          "DottedUnderline", "Box", "Circle", "MarginLine", "Bold", "Italic")
                             VALUES (@LayerId, @Name, @Style - 1, @Background, @Brackets, @Quotes, @QuotesDouble, @Underline, @DottedUnderline, @Box, @Circle,
                                     @MarginLine, @Bold, @Italic)
                             RETURNING "Id"
                             """;
        const string span = """
                            INSERT INTO "unshackled-word"."ColorSpans" ("LayerId", "StyleId", "BibleBookId", "Chapter")
                            VALUES (@LayerId, @StyleId, @Book, @Chapter)
                            RETURNING "Id"
                            """;
        const string rule = """
                            INSERT INTO "unshackled-word"."ColorBulkTags" ("LayerId", "StyleId", "WordClasses", "SortOrder")
                            VALUES (@LayerId, @StyleId, @Classes::varchar(10)[], @SortOrder)
                            RETURNING "Id"
                            """;
        const string spanWords = """
                                 INSERT INTO "unshackled-word"."ColorSpanWords" ("SpanId", "LxxRefId", "Position", "Occurrence", "WordHash")
                                 SELECT *
                                 FROM unnest(@Owners, @RefIds, @Positions, @Occurrences, @Hashes)
                                 """;
        const string spanGerman = """
                                  INSERT INTO "unshackled-word"."ColorSpanGerman" ("SpanId", "HebRefId", "PositionInVerse", "Added", "WordHash")
                                  SELECT *
                                  FROM unnest(@Owners, @RefIds, @Positions, @Added, @Hashes)
                                  """;
        const string ruleKeys = """
                                INSERT INTO "unshackled-word"."ColorBulkTagKeys" ("BulkTagId", "StrongsKey", "Excluded")
                                SELECT *
                                FROM unnest(@Owners, @Keys, @Excluded)
                                """;
        const string ruleExceptions = """
                                      INSERT INTO "unshackled-word"."ColorBulkTagExceptions" ("BulkTagId", "LxxRefId", "Position", "Occurrence", "WordHash")
                                      SELECT *
                                      FROM unnest(@Owners, @RefIds, @Positions, @Occurrences, @Hashes)
                                      """;

        CommandDefinition Command(string sql, object parameters) => new(sql, parameters, transaction, cancellationToken: token);

        Task InsertWordsAsync(string sql, List<(int Owner, ColorSeedWord Word)> words) => connection.ExecuteAsync(Command(sql, new
        {
            Owners = words.Select(w => w.Owner).ToArray(),
            RefIds = words.Select(w => w.Word.LxxRefId).ToArray(),
            Positions = words.Select(w => w.Word.Position).ToArray(),
            Occurrences = words.Select(w => w.Word.Occurrence).ToArray(),
            Hashes = words.Select(w => w.Word.WordHash).ToArray(),
        }));

        var styleIds = new Dictionary<int, int>();
        foreach (var line in content.Styles)
        {
            styleIds[line.Style] = await connection.QuerySingleAsync<int>(Command(style, new
            {
                LayerId = layerId, line.Name, line.Style, line.Background, line.Brackets, line.Quotes, line.QuotesDouble, line.Underline, line.DottedUnderline,
                line.Box, line.Circle, line.MarginLine, line.Bold, line.Italic,
            }));
        }

        // one by one: the ids must rise in the order of the lines, which is the order a chapter answers in
        var words = new List<(int, ColorSeedWord)>();
        var german = new List<(int Owner, ColorSeedGerman Word)>();
        foreach (var line in content.Spans)
        {
            var id = await connection.QuerySingleAsync<int>(Command(span, new { LayerId = layerId, StyleId = styleIds[line.Style], line.Book, line.Chapter }));
            words.AddRange(ColorLayerSeedFiles.ParseWords(line.Words)!.Select(w => (id, w)));
            german.AddRange(ColorLayerSeedFiles.ParseGerman(line.German)!.Select(w => (id, w)));
        }

        var keys = new List<(int Owner, string Key, bool Excluded)>();
        var exceptions = new List<(int, ColorSeedWord)>();
        foreach (var (line, order) in content.BulkTags.Select((b, i) => (b, i)))
        {
            var id = await connection.QuerySingleAsync<int>(Command(rule,
                new { LayerId = layerId, StyleId = styleIds[line.Style], Classes = ColorLayerSeedFiles.List(line.Classes), SortOrder = order }));
            keys.AddRange(ColorLayerSeedFiles.List(line.Keys).Select(k => (id, k, false)));
            keys.AddRange(ColorLayerSeedFiles.List(line.ExcludedKeys).Select(k => (id, k, true)));
            exceptions.AddRange(ColorLayerSeedFiles.ParseWords(line.Exceptions)!.Select(w => (id, w)));
            await connection.ExecuteAsync(Command("""
                INSERT INTO "unshackled-word"."ColorBulkTagGroups" ("BulkTagId", "GroupId")
                SELECT @Id
                     , g."Id"
                FROM "unshackled-word"."ColorWordGroups" g
                WHERE 1=1
                    AND g."SeedKey"::text = ANY(@Keys)
                """, new { Id = id, Keys = ColorLayerSeedFiles.List(line.Groups) }));
        }

        await InsertWordsAsync(spanWords, words);
        await InsertWordsAsync(ruleExceptions, exceptions);
        await connection.ExecuteAsync(Command(spanGerman, new
        {
            Owners = german.Select(g => g.Owner).ToArray(),
            RefIds = german.Select(g => g.Word.HebRefId).ToArray(),
            Positions = german.Select(g => g.Word.Position).ToArray(),
            Added = german.Select(g => g.Word.Added).ToArray(),
            Hashes = german.Select(g => g.Word.WordHash).ToArray(),
        }));
        await connection.ExecuteAsync(Command(ruleKeys, new
        {
            Owners = keys.Select(k => k.Owner).ToArray(),
            Keys = keys.Select(k => k.Key).ToArray(),
            Excluded = keys.Select(k => k.Excluded).ToArray(),
        }));
    }
}
