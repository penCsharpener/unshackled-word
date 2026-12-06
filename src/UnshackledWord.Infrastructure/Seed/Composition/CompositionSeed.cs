using System.Data;
using Dapper;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.Composition;

/// <summary>
/// Reads and applies the word composition seed (roadmap 0034.4, docs/roadmaps/0034-word-composition/04-seed.md): the confirmed rows of
/// <c>StrongsCompositionChecks</c> and <c>StrongsCompositionLinks</c> as <c>composition/checks.csv</c> and <c>composition/links.csv</c>. Both tables are keyed by
/// Strong's key, so export and import are plain copies without id resolution. Every database method runs on a given connection and transaction so the tests can
/// roll back; <see cref="CompositionSeedService"/> adds the files. Rules: proposals never leave the database and are never touched by an import; the files carry no
/// user, run, note or date; imported rows have <c>UserId</c> NULL.
/// </summary>
public static class CompositionSeed
{
    public const string Kind = "composition";

    /// <summary>Counts of the import report; every count is a number of Strong's keys (one set = the check row and the links of a key) except <see cref="Skipped"/>.</summary>
    public const string Inserted = "inserted";

    public const string Updated = "updated";
    public const string Unchanged = "unchanged";

    /// <summary>A local <c>human</c> set that a differing, lower-ranked seed set did not replace.</summary>
    public const string KeptHuman = "keptHuman";

    /// <summary>A local <c>ai</c>, <c>vocab</c> or <c>text-parse</c> set that a differing seed set of a lower source rank did not replace.</summary>
    public const string KeptHigher = "keptHigher";

    /// <summary>Keys with an invalid or duplicate line in the files; the whole key is skipped.</summary>
    public const string Skipped = "skipped";

    /// <summary>Keys of the files that are not in this installation's lexicon (<c>StepStrongsLexicon.StrongsKey</c>); they are imported anyway.</summary>
    public const string UnknownKeys = "unknownKeys";

    public const string ChecksCount = "checks";
    public const string LinksCount = "links";
    public const string SkippedList = "skippedRows";

    // ---- files -------------------------------------------------------------------------------------------------------------------

    public static (byte[] Bytes, string Sha256) SerializeChecks(IEnumerable<CompositionCheckSeedLine> lines) =>
        SeedCsv.Serialize<CompositionCheckSeedLine, CompositionCheckSeedLineMap>(lines);

    public static (byte[] Bytes, string Sha256) SerializeLinks(IEnumerable<CompositionLinkSeedLine> lines) =>
        SeedCsv.Serialize<CompositionLinkSeedLine, CompositionLinkSeedLineMap>(lines);

    public static List<CompositionCheckSeedLine> ParseChecks(byte[] bytes) => SeedCsv.Read<CompositionCheckSeedLine, CompositionCheckSeedLineMap>(bytes);

    public static List<CompositionLinkSeedLine> ParseLinks(byte[] bytes) => SeedCsv.Read<CompositionLinkSeedLine, CompositionLinkSeedLineMap>(bytes);

    // ---- export ------------------------------------------------------------------------------------------------------------------

    private sealed class LinkRow
    {
        public string Key { get; set; } = string.Empty;
        public int Position { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string? ComponentKey { get; set; }
        public string? ComponentForm { get; set; }
        public bool Hedged { get; set; }
        public string Source { get; set; } = string.Empty;
    }

    /// <summary>Every confirmed check as seed line, sorted by key (ordinal).</summary>
    public static async Task<List<CompositionCheckSeedLine>> ReadChecksAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT c."Key"
                                , c."Outcome"
                                , c."Source"
                           FROM "unshackled-word"."StrongsCompositionChecks" c
                           WHERE 1=1
                               AND c."Status" = 'confirmed'
                           ORDER BY c."Key" COLLATE "C"
                           """;

        var rows = await connection.QueryAsync<CompositionCheckSeedLine>(new CommandDefinition(sql, null, transaction, cancellationToken: token));

        return rows.ToList();
    }

    /// <summary>Every confirmed link as seed line, sorted by key (ordinal), then position.</summary>
    public static async Task<List<CompositionLinkSeedLine>> ReadLinksAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT l."ParentKey" "Key"
                                , l."Position"
                                , l."Kind"
                                , l."ComponentKey"
                                , l."ComponentForm"
                                , l."Hedged"
                                , l."Source"
                           FROM "unshackled-word"."StrongsCompositionLinks" l
                           WHERE 1=1
                               AND l."Status" = 'confirmed'
                           ORDER BY l."ParentKey" COLLATE "C"
                                  , l."Position"
                           """;

        var rows = await connection.QueryAsync<LinkRow>(new CommandDefinition(sql, null, transaction, cancellationToken: token));

        return rows.Select(r => new CompositionLinkSeedLine
        {
            Key = r.Key, Position = r.Position, Kind = r.Kind, ComponentKey = r.ComponentKey, ComponentForm = r.ComponentForm, Hedged = r.Hedged ? 1 : 0, Source = r.Source,
        }).ToList();
    }

    // ---- sets: validation and the decision (pure, no database) ---------------------------------------------------------------------

    /// <summary>The seed rows of one Strong's key: its check (may be missing) and its links in position order.</summary>
    public sealed record KeySet(string Key, CompositionCheckSeedLine? Check, IReadOnlyList<CompositionLinkSeedLine> Links)
    {
        /// <summary>True when the check or one link has source <c>human</c>.</summary>
        public bool IsHuman => Check?.Source == StrongsComposition.SourceHuman || Links.Any(l => l.Source == StrongsComposition.SourceHuman);

        /// <summary>Source rank of the set (human &gt; ai &gt; vocab &gt; text-parse): the highest rank of its check and links; -1 for an empty set.</summary>
        public int Rank => Links.Select(l => SourceRank(l.Source)).Concat(Check is null ? [] : [SourceRank(Check.Source)]).DefaultIfEmpty(-1).Max();

        /// <summary>Same check (outcome, source) and the same links in the same order, empty and missing component values being equal.</summary>
        public bool SameAs(KeySet other) =>
            (Check is null && other.Check is null || Check is not null && other.Check is not null && Check.Outcome == other.Check.Outcome && Check.Source == other.Check.Source)
            && Links.Count == other.Links.Count
            && Links.Zip(other.Links).All(p => LinkIdentity(p.First) == LinkIdentity(p.Second));
    }

    /// <summary>Priority of a source for the import: human 3, confirmed ai 2, vocab 1, text-parse 0 (unknown values rank below text-parse).</summary>
    public static int SourceRank(string? source) => source switch
    {
        StrongsComposition.SourceHuman => 3,
        StrongsComposition.SourceAi => 2,
        StrongsComposition.SourceVocab => 1,
        StrongsComposition.SourceTextParse => 0,
        _ => -1,
    };

    private static (int, string, string, string, int, string) LinkIdentity(CompositionLinkSeedLine l) =>
        (l.Position, l.Kind, l.ComponentKey ?? string.Empty, l.ComponentForm ?? string.Empty, l.Hedged, l.Source);

    public enum Decision
    {
        Insert,
        Replace,
        Unchanged,
        KeepHuman,
        KeepHigher,
    }

    /// <summary>
    /// What an import does with the seed set of a key: no local set = insert; equal sets = unchanged; a differing seed set replaces the local one only when its source rank
    /// (<see cref="KeySet.Rank"/>: human &gt; ai &gt; vocab &gt; text-parse) is equal or higher, otherwise the local set is kept (<see cref="Decision.KeepHuman"/> for a local
    /// <c>human</c> set, <see cref="Decision.KeepHigher"/> for the others).
    /// </summary>
    public static Decision Decide(KeySet? local, KeySet seed)
    {
        if (local is null || local.Check is null && local.Links.Count == 0)
        {
            return Decision.Insert;
        }

        if (local.SameAs(seed))
        {
            return Decision.Unchanged;
        }

        if (seed.Rank >= local.Rank)
        {
            return Decision.Replace;
        }

        return local.IsHuman ? Decision.KeepHuman : Decision.KeepHigher;
    }

    /// <summary>
    /// Groups the lines by key and drops every key with an invalid line (bad key, outcome, source or kind, position below 1, no component, a part that is the word itself,
    /// two lines for one check or one position). Returns the valid sets in key order and a message per dropped key.
    /// </summary>
    public static (List<KeySet> Sets, List<string> Problems) BuildSets(IEnumerable<CompositionCheckSeedLine> checks, IEnumerable<CompositionLinkSeedLine> links)
    {
        var problems = new Dictionary<string, string>(StringComparer.Ordinal);
        var checkByKey = new Dictionary<string, CompositionCheckSeedLine>(StringComparer.Ordinal);
        var linksByKey = new Dictionary<string, List<CompositionLinkSeedLine>>(StringComparer.Ordinal);

        foreach (var check in checks)
        {
            var problem = ValidateCheck(check);
            if (problem is null && checkByKey.ContainsKey(check.Key))
            {
                problem = "duplicate check line";
            }

            if (problem is not null)
            {
                problems.TryAdd(check.Key, $"{check.Key}: {problem}");
                continue;
            }

            checkByKey[check.Key] = check;
        }

        foreach (var link in links)
        {
            var problem = ValidateLink(link);
            if (problem is null && linksByKey.TryGetValue(link.Key, out var seen) && seen.Any(l => l.Position == link.Position))
            {
                problem = $"duplicate position {link.Position}";
            }

            if (problem is not null)
            {
                problems.TryAdd(link.Key, $"{link.Key}: {problem}");
                continue;
            }

            if (!linksByKey.TryGetValue(link.Key, out var list))
            {
                linksByKey[link.Key] = list = [];
            }

            list.Add(link);
        }

        var keys = checkByKey.Keys.Concat(linksByKey.Keys).Where(k => !problems.ContainsKey(k)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var sets = keys
            .Select(k => new KeySet(k, checkByKey.GetValueOrDefault(k), linksByKey.TryGetValue(k, out var l) ? [.. l.OrderBy(x => x.Position)] : []))
            .ToList();

        return (sets, problems.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value).ToList());
    }

    private static string? ValidateCheck(CompositionCheckSeedLine line)
    {
        if (!StrongsComposition.IsValidKey(line.Key))
        {
            return "invalid key";
        }

        if (!StrongsComposition.Outcomes.Contains(line.Outcome))
        {
            return $"unknown outcome '{line.Outcome}'";
        }

        return StrongsComposition.Sources.Contains(line.Source) ? null : $"unknown source '{line.Source}'";
    }

    private static string? ValidateLink(CompositionLinkSeedLine line)
    {
        if (!StrongsComposition.IsValidKey(line.Key))
        {
            return "invalid key";
        }

        if (line.Position < 1)
        {
            return $"invalid position {line.Position}";
        }

        if (!StrongsComposition.Kinds.Contains(line.Kind))
        {
            return $"unknown kind '{line.Kind}'";
        }

        if (!StrongsComposition.Sources.Contains(line.Source))
        {
            return $"unknown source '{line.Source}'";
        }

        if (line.Hedged is not (0 or 1))
        {
            return $"invalid hedged '{line.Hedged}'";
        }

        var componentKey = string.IsNullOrEmpty(line.ComponentKey) ? null : line.ComponentKey;
        var componentForm = string.IsNullOrEmpty(line.ComponentForm) ? null : line.ComponentForm;
        if (componentKey is null && componentForm is null)
        {
            return "no component (key and form empty)";
        }

        if (componentKey is not null && !StrongsComposition.IsValidKey(componentKey))
        {
            return $"invalid component key '{componentKey}'";
        }

        if (componentKey == line.Key)
        {
            return "a word cannot be its own part";
        }

        return componentForm is { Length: > 30 } ? "component form longer than 30 characters" : null;
    }

    // ---- import ------------------------------------------------------------------------------------------------------------------

    private sealed class LocalCheckRow
    {
        public string Key { get; set; } = string.Empty;
        public string Outcome { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    /// <summary>The confirmed rows of the given keys as sets (keys without a row are absent).</summary>
    private static async Task<Dictionary<string, KeySet>> ReadLocalAsync(IDbConnection connection, IDbTransaction transaction, string[] keys, CancellationToken token)
    {
        var checks = (await connection.QueryAsync<LocalCheckRow>(new CommandDefinition("""
            SELECT c."Key"
                 , c."Outcome"
                 , c."Source"
            FROM "unshackled-word"."StrongsCompositionChecks" c
            WHERE 1=1
                AND c."Status" = 'confirmed'
                AND c."Key" = ANY(@Keys)
            """, new { Keys = keys }, transaction, cancellationToken: token))).ToDictionary(c => c.Key, StringComparer.Ordinal);

        var links = (await connection.QueryAsync<LinkRow>(new CommandDefinition("""
            SELECT l."ParentKey" "Key"
                 , l."Position"
                 , l."Kind"
                 , l."ComponentKey"
                 , l."ComponentForm"
                 , l."Hedged"
                 , l."Source"
            FROM "unshackled-word"."StrongsCompositionLinks" l
            WHERE 1=1
                AND l."Status" = 'confirmed'
                AND l."ParentKey" = ANY(@Keys)
            ORDER BY l."ParentKey"
                   , l."Position"
            """, new { Keys = keys }, transaction, cancellationToken: token))).ToLookup(l => l.Key, StringComparer.Ordinal);

        var result = new Dictionary<string, KeySet>(StringComparer.Ordinal);
        foreach (var key in checks.Keys.Concat(links.Select(g => g.Key)).Distinct(StringComparer.Ordinal))
        {
            var check = checks.TryGetValue(key, out var c) ? new CompositionCheckSeedLine { Key = key, Outcome = c.Outcome, Source = c.Source } : null;
            var keyLinks = links[key].Select(r => new CompositionLinkSeedLine
            {
                Key = key, Position = r.Position, Kind = r.Kind, ComponentKey = r.ComponentKey, ComponentForm = r.ComponentForm, Hedged = r.Hedged ? 1 : 0, Source = r.Source,
            }).ToList();
            result[key] = new KeySet(key, check, keyLinks);
        }

        return result;
    }

    /// <summary>
    /// Applies the files to the confirmed layer, one Strong's key at a time (see <see cref="Decide"/>); rows of a changed key are replaced as a whole. Proposed rows are not
    /// touched. A key that is not in the lexicon is imported anyway and counted in <see cref="UnknownKeys"/>. A second import of the same files changes nothing.
    /// </summary>
    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyList<CompositionCheckSeedLine> checkLines,
        IReadOnlyList<CompositionLinkSeedLine> linkLines, IProgress<string>? progress, CancellationToken token = default)
    {
        progress?.Report($"Importing {checkLines.Count} composition checks and {linkLines.Count} links");

        var (sets, problems) = BuildSets(checkLines, linkLines);
        var keys = sets.Select(s => s.Key).ToArray();
        var local = keys.Length == 0 ? [] : await ReadLocalAsync(connection, transaction, keys, token);

        var known = keys.Length == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : (await connection.QueryAsync<string>(new CommandDefinition("""
                SELECT DISTINCT s."StrongsKey"
                FROM "unshackled-word"."StepStrongsLexicon" s
                WHERE 1=1
                    AND s."StrongsKey" = ANY(@Keys)
                """, new { Keys = keys }, transaction, cancellationToken: token))).ToHashSet(StringComparer.Ordinal);

        int inserted = 0, updated = 0, unchanged = 0, keptHuman = 0, keptHigher = 0;
        var write = new List<KeySet>();
        var replace = new List<string>();
        foreach (var set in sets)
        {
            switch (Decide(local.GetValueOrDefault(set.Key), set))
            {
                case Decision.Insert:
                    inserted++;
                    write.Add(set);
                    break;
                case Decision.Replace:
                    updated++;
                    write.Add(set);
                    replace.Add(set.Key);
                    break;
                case Decision.Unchanged:
                    unchanged++;
                    break;
                case Decision.KeepHuman:
                    keptHuman++;
                    break;
                default:
                    keptHigher++;
                    break;
            }
        }

        if (replace.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                DELETE FROM "unshackled-word"."StrongsCompositionChecks"
                WHERE 1=1
                    AND "Status" = 'confirmed'
                    AND "Key" = ANY(@Keys)
                """, new { Keys = replace.ToArray() }, transaction, cancellationToken: token));
            await connection.ExecuteAsync(new CommandDefinition("""
                DELETE FROM "unshackled-word"."StrongsCompositionLinks"
                WHERE 1=1
                    AND "Status" = 'confirmed'
                    AND "ParentKey" = ANY(@Keys)
                """, new { Keys = replace.ToArray() }, transaction, cancellationToken: token));
        }

        var checkRows = write.Where(s => s.Check is not null).Select(s => new { s.Key, s.Check!.Outcome, s.Check.Source }).ToList();
        if (checkRows.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "UserId", "UpdatedAt")
                VALUES (@Key, 'confirmed', @Outcome, @Source, NULL, now())
                """, checkRows, transaction, cancellationToken: token));
        }

        var linkRows = write.SelectMany(s => s.Links).Select(l => new
        {
            l.Key, Position = (short)l.Position, l.Kind, ComponentKey = Blank(l.ComponentKey), ComponentForm = Blank(l.ComponentForm), Hedged = l.Hedged == 1, l.Source,
        }).ToList();
        if (linkRows.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Hedged", "Source", "UserId", "UpdatedAt")
                VALUES (@Key, 'confirmed', @Position, @ComponentKey, @ComponentForm, @Kind, @Hedged, @Source, NULL, now())
                """, linkRows, transaction, cancellationToken: token));
        }

        var unknown = keys.Where(k => !known.Contains(k)).ToList();
        var report = new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, unchanged)
            .WithCount(KeptHuman, keptHuman)
            .WithCount(KeptHigher, keptHigher)
            .WithCount(Skipped, problems.Count)
            .WithCount(UnknownKeys, unknown.Count);
        if (problems.Count > 0)
        {
            report.AddList(SkippedList, problems, p => p);
        }

        return report;
    }

    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
