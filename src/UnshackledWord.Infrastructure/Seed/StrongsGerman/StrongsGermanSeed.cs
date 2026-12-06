using System.Data;
using Dapper;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.StrongsGerman;

/// <summary>
/// Reads and applies the seed of the German Strong's texts (roadmap 0036, docs/roadmaps/0036-strongs-german-texts/01-design.md): the approved and proposed rows of
/// <c>StrongsGermanTexts</c> (column <c>Status</c>) as <c>strongs-german/texts.csv</c>. Keyed by Strong's key and kind, so export and import are plain copies. Same rules as the
/// composition seed (roadmap 0034/0035): proposals are exported too, an import never lets a proposal replace or touch an approved text, a differing approved seed text
/// replaces the local one only when its source ranks equal or higher (human &gt; ai), see <see cref="Plan"/>. The file carries no English text, user, run, model or date;
/// imported rows have <c>UserId</c>, <c>AgentRunId</c> and <c>Model</c> NULL. Every database method runs on a given connection and transaction so the tests can roll back.
/// </summary>
public static class StrongsGermanSeed
{
    public const string Kind = "strongs-german";

    /// <summary>Approved seed texts inserted (no local approved text).</summary>
    public const string Inserted = "inserted";

    /// <summary>Approved seed texts that replaced a differing local approved text.</summary>
    public const string Updated = "updated";

    /// <summary>Approved and proposed seed texts equal to the local ones.</summary>
    public const string Unchanged = "unchanged";

    /// <summary>A local <c>human</c> text that a differing <c>ai</c> seed text did not replace.</summary>
    public const string KeptHuman = "keptHuman";

    /// <summary>Lines dropped as invalid or duplicate (key, kind and status).</summary>
    public const string Skipped = "skipped";

    public const string ProposalsInserted = "proposalsInserted";

    /// <summary><see cref="KeptLocalProposal"/> plus <see cref="SkippedProposal"/>.</summary>
    public const string ProposalsKept = "proposalsKept";

    /// <summary>A differing local proposal that the proposed seed text did not replace.</summary>
    public const string KeptLocalProposal = "keptLocalProposal";

    /// <summary>A proposed seed text dropped because an approved text exists (local, or imported from the same seed).</summary>
    public const string SkippedProposal = "skippedProposal";

    /// <summary>Keys whose English source is not in this installation (lexicon: <c>StepStrongsLexicon.StrongsKey</c>, dictionary kinds: <c>StrongsDictionary.Key</c>); imported anyway.</summary>
    public const string UnknownKeys = "unknownKeys";

    public const string TextsCount = "texts";
    public const string SkippedList = "skippedRows";

    // ---- file --------------------------------------------------------------------------------------------------------------------

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<StrongsGermanSeedLine> lines) => SeedCsv.Serialize<StrongsGermanSeedLine, StrongsGermanSeedLineMap>(lines);

    public static List<StrongsGermanSeedLine> Parse(byte[] bytes) => SeedCsv.Read<StrongsGermanSeedLine, StrongsGermanSeedLineMap>(bytes);

    // ---- export ------------------------------------------------------------------------------------------------------------------

    /// <summary>Every text (approved and proposed) as seed line, sorted by key (ordinal), kind, then status (approved first).</summary>
    public static async Task<List<StrongsGermanSeedLine>> ReadAsync(IDbConnection connection, IDbTransaction? transaction, CancellationToken token = default)
    {
        const string sql = """
                           SELECT t."Key"
                                , t."Kind"
                                , t."Status"
                                , t."Source"
                                , t."SourceHash"
                                , t."Text"
                           FROM "unshackled-word"."StrongsGermanTexts" t
                           ORDER BY t."Key" COLLATE "C"
                                  , t."Kind" COLLATE "C"
                                  , t."Status" COLLATE "C"
                           """;

        var rows = await connection.QueryAsync<StrongsGermanSeedLine>(new CommandDefinition(sql, null, transaction, cancellationToken: token));

        return rows.ToList();
    }

    // ---- decision (pure, no database) --------------------------------------------------------------------------------------------

    /// <summary>The text of one key, kind and status as the import compares it.</summary>
    public sealed record TextState(string Text, string Source, string? SourceHash)
    {
        /// <summary>Same text and source; the hash is not compared (it only marks outdated translations).</summary>
        public bool SameAs(TextState other) => Text == other.Text && Source == other.Source;
    }

    /// <summary>human 1, ai 0, unknown -1.</summary>
    public static int SourceRank(string? source) => source switch
    {
        StrongsGermanText.SourceHuman => 1,
        StrongsGermanText.SourceAi => 0,
        _ => -1,
    };

    public enum ApprovedDecision
    {
        Insert,
        Replace,
        Unchanged,
        KeepHuman,
    }

    public enum ProposalDecision
    {
        /// <summary>No approved text after the import and no local proposal.</summary>
        Insert,

        /// <summary>A differing local proposal: it is kept.</summary>
        KeepLocalProposal,

        /// <summary>An approved text exists after the import (local, or from the same seed): the proposed seed text is dropped.</summary>
        SkipApprovedExists,

        /// <summary>The local proposal equals the proposed seed text.</summary>
        Unchanged,
    }

    /// <param name="Approved">Decision for the approved seed text; null when the seed has none.</param>
    /// <param name="Proposal">Decision for the proposed seed text; null when the seed has none.</param>
    /// <param name="DiscardLocalProposal">True when the approved seed text is written: the local proposal is deleted, as when approving.</param>
    public sealed record TextPlan(ApprovedDecision? Approved, ProposalDecision? Proposal, bool DiscardLocalProposal);

    /// <summary>
    /// The decision for one key and kind (any of the four texts may be missing). Approved: none local = insert; equal = unchanged; differing = replace when the seed's source
    /// ranks equal or higher (human &gt; ai), otherwise the local <c>human</c> text is kept. A written approved text discards the local proposal. Proposed: never replaces or
    /// touches an approved text and is dropped when one exists after the import; otherwise inserted when there is no local proposal, a local proposal is kept.
    /// </summary>
    public static TextPlan Plan(TextState? localApproved, TextState? localProposed, TextState? seedApproved, TextState? seedProposed)
    {
        ApprovedDecision? approved = null;
        if (seedApproved is not null)
        {
            approved = localApproved is null ? ApprovedDecision.Insert
                : localApproved.SameAs(seedApproved) ? ApprovedDecision.Unchanged
                : SourceRank(seedApproved.Source) >= SourceRank(localApproved.Source) ? ApprovedDecision.Replace
                : ApprovedDecision.KeepHuman;
        }

        ProposalDecision? proposal = null;
        if (seedProposed is not null)
        {
            proposal = localApproved is not null || seedApproved is not null ? ProposalDecision.SkipApprovedExists
                : localProposed is null ? ProposalDecision.Insert
                : localProposed.SameAs(seedProposed) ? ProposalDecision.Unchanged
                : ProposalDecision.KeepLocalProposal;
        }

        var written = approved is ApprovedDecision.Insert or ApprovedDecision.Replace;

        return new TextPlan(approved, proposal, written && localProposed is not null);
    }

    /// <summary>
    /// Drops invalid lines (bad key for the kind, kind, status, source or hash, empty or too long text) and every line of a (key, kind, status) that occurs twice.
    /// Returns the valid lines in file order and one message per dropped line.
    /// </summary>
    public static (List<StrongsGermanSeedLine> Lines, List<string> Problems) Validate(IEnumerable<StrongsGermanSeedLine> lines)
    {
        var problems = new List<string>();
        var valid = new List<StrongsGermanSeedLine>();
        foreach (var line in lines)
        {
            line.SourceHash = string.IsNullOrEmpty(line.SourceHash) ? null : line.SourceHash;
            var problem = ValidateLine(line);
            if (problem is null)
            {
                valid.Add(line);
            }
            else
            {
                problems.Add($"{line.Key} {line.Kind} {line.Status}: {problem}");
            }
        }

        var duplicates = valid.GroupBy(l => (l.Key, l.Kind, l.Status)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        problems.AddRange(duplicates.Select(d => $"{d.Key} {d.Kind} {d.Status}: duplicate line"));

        return (valid.Where(l => !duplicates.Contains((l.Key, l.Kind, l.Status))).ToList(), problems);
    }

    private static string? ValidateLine(StrongsGermanSeedLine line)
    {
        if (!StrongsGermanText.IsKind(line.Kind))
        {
            return $"unknown kind '{line.Kind}'";
        }

        if (!StrongsGermanText.IsValidKey(line.Kind, line.Key))
        {
            return "invalid key";
        }

        if (!StrongsGermanText.IsStatus(line.Status))
        {
            return $"unknown status '{line.Status}'";
        }

        if (!StrongsGermanText.IsSource(line.Source))
        {
            return $"unknown source '{line.Source}'";
        }

        if (!StrongsGermanText.IsValidHash(line.SourceHash))
        {
            return "invalid source hash";
        }

        if (string.IsNullOrWhiteSpace(line.Text))
        {
            return "empty text";
        }

        return line.Text.Length > StrongsGermanText.MaxTextLength ? $"text longer than {StrongsGermanText.MaxTextLength} characters" : null;
    }

    // ---- import ------------------------------------------------------------------------------------------------------------------

    private sealed class LocalRow
    {
        public string Key { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string? SourceHash { get; set; }
    }

    /// <summary>
    /// Applies the lines text by text (see <see cref="Plan"/>). A key whose English source is missing here is imported anyway and counted in <see cref="UnknownKeys"/>.
    /// A second import of the same file changes nothing.
    /// </summary>
    public static async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, IReadOnlyList<StrongsGermanSeedLine> fileLines,
        IProgress<string>? progress, CancellationToken token = default)
    {
        progress?.Report($"Importing {fileLines.Count} German Strong's texts");

        var (lines, problems) = Validate(fileLines);
        var keys = lines.Select(l => l.Key).Distinct(StringComparer.Ordinal).ToArray();

        var local = keys.Length == 0
            ? []
            : (await connection.QueryAsync<LocalRow>(new CommandDefinition("""
                SELECT t."Key"
                     , t."Kind"
                     , t."Status"
                     , t."Text"
                     , t."Source"
                     , t."SourceHash"
                FROM "unshackled-word"."StrongsGermanTexts" t
                WHERE 1=1
                    AND t."Key" = ANY(@Keys)
                """, new { Keys = keys }, transaction, cancellationToken: token))).ToDictionary(r => (r.Key, r.Kind, r.Status), r => new TextState(r.Text, r.Source, r.SourceHash));

        var seed = lines.ToDictionary(l => (l.Key, l.Kind, l.Status), l => l);

        int inserted = 0, updated = 0, unchanged = 0, keptHuman = 0, proposalsInserted = 0, keptLocalProposal = 0, skippedProposal = 0;
        var write = new List<StrongsGermanSeedLine>();
        var deleteApproved = new List<(string Key, string Kind)>();
        var deleteProposed = new List<(string Key, string Kind)>();
        foreach (var (key, kind) in lines.Select(l => (l.Key, l.Kind)).Distinct().OrderBy(k => k.Key, StringComparer.Ordinal).ThenBy(k => k.Kind, StringComparer.Ordinal))
        {
            var seedApproved = seed.GetValueOrDefault((key, kind, StrongsGermanText.Approved));
            var seedProposed = seed.GetValueOrDefault((key, kind, StrongsGermanText.Proposed));
            var localApproved = local.GetValueOrDefault((key, kind, StrongsGermanText.Approved));
            var plan = Plan(localApproved, local.GetValueOrDefault((key, kind, StrongsGermanText.Proposed)), State(seedApproved), State(seedProposed));

            switch (plan.Approved)
            {
                case ApprovedDecision.Insert:
                    inserted++;
                    write.Add(seedApproved!);
                    break;
                case ApprovedDecision.Replace:
                    updated++;
                    write.Add(seedApproved!);
                    deleteApproved.Add((key, kind));
                    break;
                case ApprovedDecision.Unchanged:
                    unchanged++;
                    break;
                case ApprovedDecision.KeepHuman:
                    keptHuman++;
                    break;
            }

            switch (plan.Proposal)
            {
                case ProposalDecision.Insert:
                    proposalsInserted++;
                    write.Add(seedProposed!);
                    break;
                case ProposalDecision.Unchanged:
                    unchanged++;
                    break;
                case ProposalDecision.KeepLocalProposal:
                    keptLocalProposal++;
                    break;
                case ProposalDecision.SkipApprovedExists:
                    skippedProposal++;
                    break;
            }

            if (plan.DiscardLocalProposal)
            {
                deleteProposed.Add((key, kind));
            }
        }

        await DeleteAsync(connection, transaction, StrongsGermanText.Approved, deleteApproved, token);
        await DeleteAsync(connection, transaction, StrongsGermanText.Proposed, deleteProposed, token);

        if (write.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO "unshackled-word"."StrongsGermanTexts" ("Key", "Kind", "Status", "Text", "Source", "SourceHash", "Model", "AgentRunId", "UserId", "UpdatedAt")
                VALUES (@Key, @Kind, @Status, @Text, @Source, @SourceHash, NULL, NULL, NULL, now())
                """, write, transaction, cancellationToken: token));
        }

        var unknown = await CountUnknownKeysAsync(connection, transaction, lines, token);
        var report = new SeedStepReport { Kind = Kind, Action = "import" }
            .WithCount(Inserted, inserted)
            .WithCount(Updated, updated)
            .WithCount(Unchanged, unchanged)
            .WithCount(KeptHuman, keptHuman)
            .WithCount(ProposalsInserted, proposalsInserted)
            .WithCount(ProposalsKept, keptLocalProposal + skippedProposal)
            .WithCount(KeptLocalProposal, keptLocalProposal)
            .WithCount(SkippedProposal, skippedProposal)
            .WithCount(Skipped, problems.Count)
            .WithCount(UnknownKeys, unknown);
        if (problems.Count > 0)
        {
            report.AddList(SkippedList, problems, p => p);
        }

        return report;
    }

    private static TextState? State(StrongsGermanSeedLine? line) => line is null ? null : new TextState(line.Text, line.Source, line.SourceHash);

    /// <summary>Distinct keys without their English source: lexicon keys missing in <c>StepStrongsLexicon</c>, dictionary keys missing in <c>StrongsDictionary</c>.</summary>
    private static async Task<int> CountUnknownKeysAsync(IDbConnection connection, IDbTransaction transaction, List<StrongsGermanSeedLine> lines, CancellationToken token)
    {
        var lexiconKeys = lines.Where(l => l.Kind == StrongsGermanText.KindLexicon).Select(l => l.Key).Distinct(StringComparer.Ordinal).ToArray();
        var dictionaryKeys = lines.Where(l => l.Kind != StrongsGermanText.KindLexicon).Select(l => l.Key).Distinct(StringComparer.Ordinal).ToArray();

        var knownLexicon = lexiconKeys.Length == 0 ? 0 : await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(DISTINCT s."StrongsKey")
            FROM "unshackled-word"."StepStrongsLexicon" s
            WHERE 1=1
                AND s."StrongsKey" = ANY(@Keys)
            """, new { Keys = lexiconKeys }, transaction, cancellationToken: token));
        var knownDictionary = dictionaryKeys.Length == 0 ? 0 : await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(*)
            FROM "unshackled-word"."StrongsDictionary" d
            WHERE 1=1
                AND d."Key" = ANY(@Keys)
            """, new { Keys = dictionaryKeys }, transaction, cancellationToken: token));

        return lexiconKeys.Length - knownLexicon + dictionaryKeys.Length - knownDictionary;
    }

    /// <summary>Deletes the rows of the given keys and kinds with the given status (no-op for an empty list).</summary>
    private static async Task DeleteAsync(IDbConnection connection, IDbTransaction transaction, string status, List<(string Key, string Kind)> texts, CancellationToken token)
    {
        if (texts.Count == 0)
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM "unshackled-word"."StrongsGermanTexts" t
            USING unnest(@Keys, @Kinds) AS d("Key", "Kind")
            WHERE 1=1
                AND t."Status" = @Status
                AND t."Key" = d."Key"
                AND t."Kind" = d."Kind"
            """, new { Status = status, Keys = texts.Select(t => t.Key).ToArray(), Kinds = texts.Select(t => t.Kind).ToArray() }, transaction, cancellationToken: token));
    }
}
