using System.Data;
using Dapper;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.Composition;

/// <summary>
/// Reads and applies the word composition seed (roadmap 0034.4, docs/roadmaps/0034-word-composition/04-seed.md): the confirmed and proposed rows of
/// <c>StrongsCompositionChecks</c> and <c>StrongsCompositionLinks</c> (column <c>Status</c>) as <c>composition/checks.csv</c> and <c>composition/links.csv</c>. Both tables are keyed by
/// Strong's key, so export and import are plain copies without id resolution. Every database method runs on a given connection and transaction so the tests can
/// roll back; <see cref="CompositionSeedService"/> adds the files. Rules (maintainer decision 2026-12-06): proposals are exported too (an AI run costs real money) and an import never lets a proposal
/// replace or touch a confirmed set, see <see cref="Plan"/>; the files carry no id, user, run, note or date; imported rows have <c>UserId</c> and <c>AgentRunId</c> NULL.
/// </summary>
public static class CompositionSeed
{
    public const string Kind = "composition";

    /// <summary>
    /// Counts of the import report; every count is a number of sets (the check row and the links of a key and status) except <see cref="Skipped"/> (keys) and
    /// <see cref="UnknownKeys"/> (keys). <see cref="Inserted"/>, <see cref="Updated"/>, <see cref="KeptHuman"/> and <see cref="KeptHigher"/> count confirmed sets;
    /// <see cref="Unchanged"/> counts confirmed and proposed sets.
    /// </summary>
    public const string Inserted = "inserted";

    public const string Updated = "updated";
    public const string Unchanged = "unchanged";

    /// <summary>A local <c>human</c> set that a differing, lower-ranked seed set did not replace.</summary>
    public const string KeptHuman = "keptHuman";

    /// <summary>A local <c>ai</c>, <c>vocab</c> or <c>text-parse</c> set that a differing seed set of a lower source rank did not replace.</summary>
    public const string KeptHigher = "keptHigher";

    /// <summary>Keys with an invalid or duplicate line in the files; the whole key is skipped.</summary>
    public const string Skipped = "skipped";

    /// <summary>Proposed seed sets inserted (no local confirmed set and no local proposal).</summary>
    public const string ProposalsInserted = "proposalsInserted";

    /// <summary>Proposed seed sets not applied because a local proposal or a confirmed set exists: <see cref="KeptLocalProposal"/> plus <see cref="SkippedProposal"/>.</summary>
    public const string ProposalsKept = "proposalsKept";

    /// <summary>A differing local proposal that the proposed seed set did not replace.</summary>
    public const string KeptLocalProposal = "keptLocalProposal";

    /// <summary>A proposed seed set dropped because a confirmed set exists (local, or imported from the same seed).</summary>
    public const string SkippedProposal = "skippedProposal";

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
        public string Status { get; set; } = string.Empty;
        public int Position { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string? ComponentKey { get; set; }
        public string? ComponentForm { get; set; }
        public bool Hedged { get; set; }
        public string Source { get; set; } = string.Empty;
    }

    /// <summary>Every check (confirmed and proposed) as seed line, sorted by key (ordinal), then status (confirmed first).</summary>
    public static async Task<List<CompositionCheckSeedLine>> ReadChecksAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT c."Key"
                                , c."Status"
                                , c."Outcome"
                                , c."Source"
                           FROM "unshackled-word"."StrongsCompositionChecks" c
                           ORDER BY c."Key" COLLATE "C"
                                  , c."Status" COLLATE "C"
                           """;

        var rows = await connection.QueryAsync<CompositionCheckSeedLine>(new CommandDefinition(sql, null, transaction, cancellationToken: token));

        return rows.ToList();
    }

    /// <summary>Every link (confirmed and proposed) as seed line, sorted by key (ordinal), then status (confirmed first), then position.</summary>
    public static async Task<List<CompositionLinkSeedLine>> ReadLinksAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT l."ParentKey" "Key"
                                , l."Status"
                                , l."Position"
                                , l."Kind"
                                , l."ComponentKey"
                                , l."ComponentForm"
                                , l."Hedged"
                                , l."Source"
                           FROM "unshackled-word"."StrongsCompositionLinks" l
                           ORDER BY l."ParentKey" COLLATE "C"
                                  , l."Status" COLLATE "C"
                                  , l."Position"
                           """;

        var rows = await connection.QueryAsync<LinkRow>(new CommandDefinition(sql, null, transaction, cancellationToken: token));

        return rows.Select(r => new CompositionLinkSeedLine
        {
            Key = r.Key, Status = r.Status, Position = r.Position, Kind = r.Kind, ComponentKey = r.ComponentKey, ComponentForm = r.ComponentForm, Hedged = r.Hedged ? 1 : 0,
            Source = r.Source,
        }).ToList();
    }

    // ---- sets: validation and the decision (pure, no database) ---------------------------------------------------------------------

    /// <summary>The seed rows of one Strong's key and status: its check (may be missing) and its links in position order.</summary>
    public sealed record KeySet(string Key, string Status, CompositionCheckSeedLine? Check, IReadOnlyList<CompositionLinkSeedLine> Links)
    {
        public bool IsEmpty => Check is null && Links.Count == 0;

        /// <summary>True when the check or one link has source <c>human</c>.</summary>
        public bool IsHuman => Check?.Source == StrongsComposition.SourceHuman || Links.Any(l => l.Source == StrongsComposition.SourceHuman);

        /// <summary>Source rank of the set (human &gt; ai &gt; vocab &gt; text-parse): the highest rank of its check and links; -1 for an empty set.</summary>
        public int Rank => Links.Select(l => SourceRank(l.Source)).Concat(Check is null ? [] : [SourceRank(Check.Source)]).DefaultIfEmpty(-1).Max();

        /// <summary>Same check (outcome, source) and the same links in the same order, empty and missing component values being equal; the status is not compared.</summary>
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
        if (local is null || local.IsEmpty)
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

    public enum ProposalDecision
    {
        /// <summary>No local confirmed set and no local proposal: the proposed seed set is inserted.</summary>
        Insert,

        /// <summary>A local proposal that differs: it is kept.</summary>
        KeepLocalProposal,

        /// <summary>A confirmed set exists after the import (local, or imported from the same seed): the proposed seed set is dropped.</summary>
        SkipConfirmedExists,

        /// <summary>The local proposal equals the proposed seed set.</summary>
        Unchanged,
    }

    /// <summary>What an import does with the seed sets of one key (<see cref="Plan"/>).</summary>
    /// <param name="Confirmed">Decision for the confirmed seed set; null when the seed has none.</param>
    /// <param name="Proposal">Decision for the proposed seed set; null when the seed has none.</param>
    /// <param name="DiscardLocalProposal">True when the confirmed seed set is written (insert or replace): the local proposal is deleted, as when confirming.</param>
    public sealed record KeyPlan(Decision? Confirmed, ProposalDecision? Proposal, bool DiscardLocalProposal);

    /// <summary>
    /// The decision for one key from its local sets and its seed sets (any of the four may be missing). The confirmed seed set follows <see cref="Decide"/> against the local
    /// confirmed set; when it is written, the local proposal is discarded. A proposed seed set never replaces or touches a confirmed set and is dropped when a confirmed set
    /// exists after the import; otherwise it is inserted when there is no local proposal, and a local proposal is kept (unchanged when equal). The confirmed and the
    /// proposed rule are applied independently.
    /// </summary>
    public static KeyPlan Plan(KeySet? localConfirmed, KeySet? localProposal, KeySet? seedConfirmed, KeySet? seedProposed)
    {
        var confirmed = seedConfirmed is null ? (Decision?)null : Decide(localConfirmed, seedConfirmed);
        var written = confirmed is Decision.Insert or Decision.Replace;
        var hasLocalProposal = localProposal is { IsEmpty: false };

        ProposalDecision? proposal = null;
        if (seedProposed is not null)
        {
            var confirmedAfter = localConfirmed is { IsEmpty: false } || seedConfirmed is not null;
            if (confirmedAfter)
            {
                proposal = ProposalDecision.SkipConfirmedExists;
            }
            else if (!hasLocalProposal)
            {
                proposal = ProposalDecision.Insert;
            }
            else
            {
                proposal = localProposal!.SameAs(seedProposed) ? ProposalDecision.Unchanged : ProposalDecision.KeepLocalProposal;
            }
        }

        return new KeyPlan(confirmed, proposal, written && hasLocalProposal);
    }

    /// <summary>
    /// Groups the lines by key and status and drops every key with an invalid line (bad key, status, outcome, source or kind, position below 1, no component, a part that is the word itself,
    /// two lines for one check or one position of a key and status). Returns the valid sets in key order (confirmed first) and a message per dropped key.
    /// </summary>
    public static (List<KeySet> Sets, List<string> Problems) BuildSets(IEnumerable<CompositionCheckSeedLine> checks, IEnumerable<CompositionLinkSeedLine> links)
    {
        var problems = new Dictionary<string, string>(StringComparer.Ordinal);
        var checkByKey = new Dictionary<(string, string), CompositionCheckSeedLine>();
        var linksByKey = new Dictionary<(string, string), List<CompositionLinkSeedLine>>();

        foreach (var check in checks)
        {
            var problem = ValidateCheck(check);
            if (problem is null && checkByKey.ContainsKey((check.Key, check.Status)))
            {
                problem = "duplicate check line";
            }

            if (problem is not null)
            {
                problems.TryAdd(check.Key, $"{check.Key}: {problem}");
                continue;
            }

            checkByKey[(check.Key, check.Status)] = check;
        }

        foreach (var link in links)
        {
            var problem = ValidateLink(link);
            if (problem is null && linksByKey.TryGetValue((link.Key, link.Status), out var seen) && seen.Any(l => l.Position == link.Position))
            {
                problem = $"duplicate position {link.Position}";
            }

            if (problem is not null)
            {
                problems.TryAdd(link.Key, $"{link.Key}: {problem}");
                continue;
            }

            if (!linksByKey.TryGetValue((link.Key, link.Status), out var list))
            {
                linksByKey[(link.Key, link.Status)] = list = [];
            }

            list.Add(link);
        }

        var sets = checkByKey.Keys.Concat(linksByKey.Keys)
            .Where(k => !problems.ContainsKey(k.Item1))
            .Distinct()
            .OrderBy(k => k.Item1, StringComparer.Ordinal)
            .ThenBy(k => k.Item2 == StrongsComposition.Confirmed ? 0 : 1)
            .Select(k => new KeySet(k.Item1, k.Item2, checkByKey.GetValueOrDefault(k), linksByKey.TryGetValue(k, out var l) ? [.. l.OrderBy(x => x.Position)] : []))
            .ToList();

        return (sets, problems.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value).ToList());
    }

    private static bool IsStatus(string? status) => status is StrongsComposition.Confirmed or StrongsComposition.Proposed;

    private static string? ValidateCheck(CompositionCheckSeedLine line)
    {
        if (!StrongsComposition.IsValidKey(line.Key))
        {
            return "invalid key";
        }

        if (!IsStatus(line.Status))
        {
            return $"unknown status '{line.Status}'";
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

        if (!IsStatus(line.Status))
        {
            return $"unknown status '{line.Status}'";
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
        public string Status { get; set; } = string.Empty;
        public string Outcome { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    /// <summary>The confirmed and proposed rows of the given keys as sets by (key, status); keys without a row are absent.</summary>
    private static async Task<Dictionary<(string Key, string Status), KeySet>> ReadLocalAsync(IDbConnection connection, IDbTransaction transaction, string[] keys,
        CancellationToken token)
    {
        var checks = (await connection.QueryAsync<LocalCheckRow>(new CommandDefinition("""
            SELECT c."Key"
                 , c."Status"
                 , c."Outcome"
                 , c."Source"
            FROM "unshackled-word"."StrongsCompositionChecks" c
            WHERE 1=1
                AND c."Key" = ANY(@Keys)
            """, new { Keys = keys }, transaction, cancellationToken: token))).ToDictionary(c => (c.Key, c.Status));

        var links = (await connection.QueryAsync<LinkRow>(new CommandDefinition("""
            SELECT l."ParentKey" "Key"
                 , l."Status"
                 , l."Position"
                 , l."Kind"
                 , l."ComponentKey"
                 , l."ComponentForm"
                 , l."Hedged"
                 , l."Source"
            FROM "unshackled-word"."StrongsCompositionLinks" l
            WHERE 1=1
                AND l."ParentKey" = ANY(@Keys)
            ORDER BY l."ParentKey"
                   , l."Status"
                   , l."Position"
            """, new { Keys = keys }, transaction, cancellationToken: token))).ToLookup(l => (l.Key, l.Status));

        var result = new Dictionary<(string Key, string Status), KeySet>();
        foreach (var id in checks.Keys.Concat(links.Select(g => g.Key)).Distinct())
        {
            var check = checks.TryGetValue(id, out var c) ? new CompositionCheckSeedLine { Key = id.Key, Status = id.Status, Outcome = c.Outcome, Source = c.Source } : null;
            var keyLinks = links[id].Select(r => new CompositionLinkSeedLine
            {
                Key = id.Key, Status = id.Status, Position = r.Position, Kind = r.Kind, ComponentKey = r.ComponentKey, ComponentForm = r.ComponentForm, Hedged = r.Hedged ? 1 : 0,
                Source = r.Source,
            }).ToList();
            result[id] = new KeySet(id.Key, id.Status, check, keyLinks);
        }

        return result;
    }

    /// <summary>
    /// Applies the files key by key (see <see cref="Plan"/>): a confirmed seed set follows the source rank rule against the local confirmed set and replaces it as a whole, a
    /// proposed seed set is only inserted when the key has neither a confirmed set nor a proposal. A key that is not in the lexicon is imported anyway and counted in
    /// <see cref="UnknownKeys"/>. A second import of the same files changes nothing.
    /// </summary>
    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyList<CompositionCheckSeedLine> checkLines,
        IReadOnlyList<CompositionLinkSeedLine> linkLines, IProgress<string>? progress, CancellationToken token = default)
    {
        progress?.Report($"Importing {checkLines.Count} composition checks and {linkLines.Count} links");

        var (sets, problems) = BuildSets(checkLines, linkLines);
        var keys = sets.Select(s => s.Key).Distinct(StringComparer.Ordinal).ToArray();
        var local = keys.Length == 0 ? [] : await ReadLocalAsync(connection, transaction, keys, token);

        var known = keys.Length == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : (await connection.QueryAsync<string>(new CommandDefinition("""
                SELECT DISTINCT s."StrongsKey"
                FROM "unshackled-word"."StepStrongsLexicon" s
                WHERE 1=1
                    AND s."StrongsKey" = ANY(@Keys)
                """, new { Keys = keys }, transaction, cancellationToken: token))).ToHashSet(StringComparer.Ordinal);

        int inserted = 0, updated = 0, unchanged = 0, keptHuman = 0, keptHigher = 0, proposalsInserted = 0, keptLocalProposal = 0, skippedProposal = 0;
        var write = new List<KeySet>();
        var replace = new List<string>();
        var discardProposal = new List<string>();
        foreach (var key in keys)
        {
            var plan = Plan(
                local.GetValueOrDefault((key, StrongsComposition.Confirmed)),
                local.GetValueOrDefault((key, StrongsComposition.Proposed)),
                sets.FirstOrDefault(s => s.Key == key && s.Status == StrongsComposition.Confirmed),
                sets.FirstOrDefault(s => s.Key == key && s.Status == StrongsComposition.Proposed));

            switch (plan.Confirmed)
            {
                case Decision.Insert:
                    inserted++;
                    write.Add(sets.First(s => s.Key == key && s.Status == StrongsComposition.Confirmed));
                    break;
                case Decision.Replace:
                    updated++;
                    write.Add(sets.First(s => s.Key == key && s.Status == StrongsComposition.Confirmed));
                    replace.Add(key);
                    break;
                case Decision.Unchanged:
                    unchanged++;
                    break;
                case Decision.KeepHuman:
                    keptHuman++;
                    break;
                case Decision.KeepHigher:
                    keptHigher++;
                    break;
            }

            switch (plan.Proposal)
            {
                case ProposalDecision.Insert:
                    proposalsInserted++;
                    write.Add(sets.First(s => s.Key == key && s.Status == StrongsComposition.Proposed));
                    break;
                case ProposalDecision.Unchanged:
                    unchanged++;
                    break;
                case ProposalDecision.KeepLocalProposal:
                    keptLocalProposal++;
                    break;
                case ProposalDecision.SkipConfirmedExists:
                    skippedProposal++;
                    break;
            }

            if (plan.DiscardLocalProposal)
            {
                discardProposal.Add(key);
            }
        }

        await DeleteSetsAsync(connection, transaction, StrongsComposition.Confirmed, replace, token);
        await DeleteSetsAsync(connection, transaction, StrongsComposition.Proposed, discardProposal, token);

        var checkRows = write.Where(s => s.Check is not null).Select(s => new { s.Key, s.Status, s.Check!.Outcome, s.Check.Source }).ToList();
        if (checkRows.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "UserId", "UpdatedAt")
                VALUES (@Key, @Status, @Outcome, @Source, NULL, now())
                """, checkRows, transaction, cancellationToken: token));
        }

        var linkRows = write.SelectMany(s => s.Links).Select(l => new
        {
            l.Key, l.Status, Position = (short)l.Position, l.Kind, ComponentKey = Blank(l.ComponentKey), ComponentForm = Blank(l.ComponentForm), Hedged = l.Hedged == 1, l.Source,
        }).ToList();
        if (linkRows.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Hedged", "Source", "UserId", "UpdatedAt")
                VALUES (@Key, @Status, @Position, @ComponentKey, @ComponentForm, @Kind, @Hedged, @Source, NULL, now())
                """, linkRows, transaction, cancellationToken: token));
        }

        var unknown = keys.Where(k => !known.Contains(k)).ToList();
        var report = new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, unchanged)
            .WithCount(KeptHuman, keptHuman)
            .WithCount(KeptHigher, keptHigher)
            .WithCount(ProposalsInserted, proposalsInserted)
            .WithCount(ProposalsKept, keptLocalProposal + skippedProposal)
            .WithCount(KeptLocalProposal, keptLocalProposal)
            .WithCount(SkippedProposal, skippedProposal)
            .WithCount(Skipped, problems.Count)
            .WithCount(UnknownKeys, unknown.Count);
        if (problems.Count > 0)
        {
            report.AddList(SkippedList, problems, p => p);
        }

        return report;
    }

    /// <summary>Deletes the check and the links of the given keys with the given status (no-op for an empty list).</summary>
    private static async Task DeleteSetsAsync(IDbConnection connection, IDbTransaction transaction, string status, List<string> keys, CancellationToken token)
    {
        if (keys.Count == 0)
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM "unshackled-word"."StrongsCompositionChecks"
            WHERE 1=1
                AND "Status" = @Status
                AND "Key" = ANY(@Keys)
            """, new { Status = status, Keys = keys.ToArray() }, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM "unshackled-word"."StrongsCompositionLinks"
            WHERE 1=1
                AND "Status" = @Status
                AND "ParentKey" = ANY(@Keys)
            """, new { Status = status, Keys = keys.ToArray() }, transaction, cancellationToken: token));
    }

    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
