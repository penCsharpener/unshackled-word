using System.Data;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Sync;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.Models.Vocab;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>
/// Vocab roots to composition links (roadmap 0034.10, docs/roadmaps/0034-word-composition/07-vocab.md, section 1): translates the certain root and prefix
/// information of <c>VocabStrongsRoots</c> into composition sets with Source <c>vocab</c> (<see cref="VocabCompositionTranslator"/>) and writes them as the pure
/// <see cref="VocabCompositionDecider"/> decides. Never replaces a <c>human</c> or confirmed <c>ai</c> set; replaces a confirmed <c>text-parse</c> set only where
/// that set is <c>unknown</c>; a disagreement with the text parse becomes a proposed set and is listed in the report. Idempotent: a second run writes nothing.
/// One transaction. Used by the maintainer job (<c>POST api/maintainer/composition/vocab-sync</c>), the SeedDb verb <c>composition-from-vocab</c> and the vocab seed import.
/// </summary>
public sealed class VocabCompositionSync
{
    public const string Kind = "composition";
    public const string Action = "vocabSync";
    public const string PreviewAction = "vocabSyncPreview";

    private const int ListLimit = SeedStepReport.MaxListItems;

    private const string SelectLexicon = """
        SELECT l."StrongsKey"   AS "Key"
             , l."LanguageId"
             , l."OriginalWord" AS "Word"
        FROM "unshackled-word"."StepStrongsLexicon" l
        """;

    // every key of an active vocab entry that has a root row: the main key itself and the other keys of the entry (variants, filtered by spelling in C#)
    private const string SelectRoots = """
        SELECT sk."StrongsKey"  AS "Key"
             , sr."StrongsKey"  AS "MainKey"
             , sr."Lang"::text  AS "Lang"
             , sr."Origin"
             , sr."Prefixes"
             , sr."PrefixKeys"
             , r."StrongsKey"   AS "RootKey"
             , r."Root"         AS "RootLetters"
        FROM "unshackled-word"."VocabStrongsRoots" sr
            JOIN "unshackled-word"."VocabRoots" r ON r."Id" = sr."VocabRootId"
            JOIN "unshackled-word"."VocabStrongs" m ON m."Lang" = sr."Lang" AND m."StrongsKey" = sr."StrongsKey"
            JOIN "unshackled-word"."VocabEntries" e ON e."Id" = m."VocabEntryId" AND e."RetiredAt" IS NULL
            JOIN "unshackled-word"."VocabStrongs" sk ON sk."VocabEntryId" = m."VocabEntryId" AND sk."Lang" = m."Lang"
        """;

    private const string SelectChecks = """
        SELECT c."Key", c."Status", c."Outcome", c."Source"
        FROM "unshackled-word"."StrongsCompositionChecks" c
        """;

    private const string SelectLinks = """
        SELECT k."ParentKey", k."Status", k."Position", k."ComponentKey", k."ComponentForm", k."Kind", k."Source"
        FROM "unshackled-word"."StrongsCompositionLinks" k
        """;

    // never deletes a human or ai row, whatever the caller decided
    private const string DeleteConfirmedLinks = """
        DELETE FROM "unshackled-word"."StrongsCompositionLinks"
        WHERE "ParentKey" = @Key AND "Status" = 'confirmed' AND "Source" IN ('text-parse', 'vocab')
        """;

    private const string DeleteConfirmedCheck = """
        DELETE FROM "unshackled-word"."StrongsCompositionChecks"
        WHERE "Key" = @Key AND "Status" = 'confirmed' AND "Source" IN ('text-parse', 'vocab')
        """;

    private const string DeleteProposedLinks = """
        DELETE FROM "unshackled-word"."StrongsCompositionLinks"
        WHERE "ParentKey" = @Key AND "Status" = 'proposed' AND "Source" = 'vocab'
        """;

    private const string DeleteProposedCheck = """
        DELETE FROM "unshackled-word"."StrongsCompositionChecks"
        WHERE "Key" = @Key AND "Status" = 'proposed' AND "Source" = 'vocab'
        """;

    private const string InsertCheck = """
        INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "UserId", "UpdatedAt")
        VALUES (@Key, @Status, @Outcome, 'vocab', NULL, now())
        """;

    private const string InsertLink = """
        INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Hedged", "Source", "UserId", "UpdatedAt")
        VALUES (@Key, @Status, @Position, @ComponentKey, @ComponentForm, @Kind, @Hedged, 'vocab', NULL, now())
        """;

    private readonly IDbConnectionFactory _connectionFactory;

    public VocabCompositionSync(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>Runs in its own transaction; a dry run writes nothing and returns the numbers the real run would produce.</summary>
    public async Task<SeedStepReport> RunAsync(bool dryRun, IProgress<string>? progress, CancellationToken token)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var report = await RunAsync(connection, transaction, dryRun, progress, token);
        transaction.Commit();

        return report;
    }

    /// <summary>The same run on the caller's transaction (tests roll it back).</summary>
    public static async Task<SeedStepReport> RunAsync(IDbConnection connection, IDbTransaction transaction, bool dryRun, IProgress<string>? progress, CancellationToken token = default)
    {
        progress?.Report(dryRun ? "Preview: nothing is written" : "Reading vocab roots and composition sets");

        var lexicon = (await Query<LexiconRow>(connection, transaction, SelectLexicon, token)).ToDictionary(r => r.Key, StringComparer.Ordinal);
        var roots = await Query<RootRow>(connection, transaction, SelectRoots, token);
        var checks = await Query<CheckRow>(connection, transaction, SelectChecks, token);
        var links = await Query<LinkRow>(connection, transaction, SelectLinks, token);

        var stored = StoredSets.Build(checks, links);
        var context = new CompositionValidationContext(lexicon.Values.Select(l => new CompositionLexiconKey(l.Key, l.LanguageId)), stored.ConfirmedComponents);
        string? WordOf(string key) => lexicon.TryGetValue(key, out var row) ? row.Word : null;
        int? LanguageOf(string key) => lexicon.TryGetValue(key, out var row) ? row.LanguageId : null;

        var report = new SeedStepReport { Kind = Kind, Action = dryRun ? PreviewAction : Action };
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var disagreements = new List<string>();
        var skipped = new List<(string Reason, string Key, string Text)>();
        var touched = new HashSet<string>(StringComparer.Ordinal);

        void Count(string name) => counts[name] = counts.GetValueOrDefault(name) + 1;

        var candidates = Candidates(roots, WordOf);
        counts["candidates"] = candidates.Count;
        progress?.Report($"{candidates.Count} vocab keys with a root");

        foreach (var root in candidates)
        {
            var translation = VocabCompositionTranslator.Translate(root, LanguageOf);

            if (translation.Plan is not { } plan)
            {
                Skip(root.Key, translation.SkipReason!);

                continue;
            }

            var decision = VocabCompositionDecider.Decide(plan, stored.Confirmed.GetValueOrDefault(plan.Key), stored.Proposed.GetValueOrDefault(plan.Key));

            if (decision.Disagrees)
            {
                Count("disagreements");
                disagreements.Add($"{plan.Key} {WordOf(plan.Key)}: text parse {Describe(stored.Confirmed[plan.Key], WordOf)} | vocab {Describe(plan.AsSet(), WordOf)}{(decision.Action == VocabCompositionAction.WriteProposed || decision.Action == VocabCompositionAction.Unchanged ? " (proposal)" : "")}");
            }

            var write = decision.Action is VocabCompositionAction.InsertConfirmed or VocabCompositionAction.ReplaceConfirmed or VocabCompositionAction.WriteProposed;

            if (write && plan.Parts.Any(p => p.ComponentKey is { } component && context.Reaches(component, plan.Key)))
            {
                Skip(plan.Key, VocabCompositionSkip.Cycle);

                continue;
            }

            switch (decision.Action)
            {
                case VocabCompositionAction.Skip:
                    Skip(plan.Key, decision.Reason!);

                    continue;
                case VocabCompositionAction.Unchanged:
                    Count("unchanged");
                    touched.Add(plan.Key);

                    continue;
            }

            touched.Add(plan.Key);

            if (decision.Action == VocabCompositionAction.WriteProposed)
            {
                Count("proposed");
            }
            else
            {
                Count(decision.Action == VocabCompositionAction.InsertConfirmed ? "inserted" : "replaced");

                if (plan.Outcome == StrongsComposition.Primitive)
                {
                    Count("primitive");
                }

                context.SetConfirmed(plan.Key, plan.Parts.Where(p => p.ComponentKey is not null).Select(p => p.ComponentKey!).ToList());
            }

            if (!dryRun)
            {
                await WriteAsync(connection, transaction, plan, decision.Action, token);
            }
        }

        // vocab rows whose key has no translation any more (root removed, now ambiguous ...): kept, only counted, a maintainer decides
        counts["stale"] = stored.VocabKeys.Count(k => !touched.Contains(k));
        counts["skipped"] = skipped.Count;

        foreach (var count in counts)
        {
            report.Counts[count.Key] = count.Value;
        }

        foreach (var group in skipped.GroupBy(s => s.Reason))
        {
            report.Counts["skip:" + group.Key] = group.Count();
        }

        report.Lists["disagreements"] = ToList(disagreements);
        report.Lists["skippedRows"] = ToList(skipped.OrderBy(s => s.Reason, StringComparer.Ordinal).ThenBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Text));

        return report;

        void Skip(string key, string reason)
        {
            skipped.Add((reason, key, $"{key} {WordOf(key)}: {reason}"));
        }
    }

    /// <summary>The keys to translate: every main key, and every other key of its entry with the same normalized spelling (a key with a root row of its own wins over a variant).</summary>
    public static IReadOnlyList<VocabCompositionRoot> Candidates(IEnumerable<RootRow> rows, Func<string, string?> wordOf)
    {
        var result = new Dictionary<string, VocabCompositionRoot>(StringComparer.Ordinal);

        foreach (var row in rows.OrderBy(r => r.Key == r.MainKey ? 0 : 1).ThenBy(r => r.MainKey, StringComparer.Ordinal).ThenBy(r => r.Key, StringComparer.Ordinal))
        {
            if (result.ContainsKey(row.Key))
            {
                continue;
            }

            if (row.Key != row.MainKey && (wordOf(row.Key) is not { } word || wordOf(row.MainKey) is not { } mainWord || VocabText.Normalize(word) != VocabText.Normalize(mainWord)))
            {
                continue;
            }

            result[row.Key] = new VocabCompositionRoot(row.Key, row.MainKey, row.Lang, row.Origin, row.RootKey, row.RootLetters, row.Prefixes, row.PrefixKeys ?? []);
        }

        return result.Values.OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
    }

    private static async Task WriteAsync(IDbConnection connection, IDbTransaction transaction, VocabCompositionPlan plan, VocabCompositionAction action, CancellationToken token)
    {
        var key = new { Key = plan.Key };
        // a certain plan that disagrees with a confirmed set is still only a proposal: the plan's own status would collide with that set
        var status = action == VocabCompositionAction.WriteProposed ? StrongsComposition.Proposed : plan.Status;

        if (action == VocabCompositionAction.ReplaceConfirmed)
        {
            await connection.ExecuteAsync(new CommandDefinition(DeleteConfirmedLinks, key, transaction, cancellationToken: token));
            await connection.ExecuteAsync(new CommandDefinition(DeleteConfirmedCheck, key, transaction, cancellationToken: token));
        }

        // a former proposal of the vocab itself is obsolete (replaced by the new proposal or by the confirmed set)
        await connection.ExecuteAsync(new CommandDefinition(DeleteProposedLinks, key, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(DeleteProposedCheck, key, transaction, cancellationToken: token));

        await connection.ExecuteAsync(new CommandDefinition(InsertCheck, new { plan.Key, Status = status, plan.Outcome }, transaction, cancellationToken: token));

        foreach (var part in plan.Parts)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                InsertLink,
                new { plan.Key, Status = status, Position = (short)part.Position, part.ComponentKey, part.ComponentForm, part.Kind, part.Hedged },
                transaction,
                cancellationToken: token));
        }
    }

    private static string Describe(CompositionExistingSet set, Func<string, string?> wordOf) =>
        CompositionSiblings.Render(set.Parts.Select(p => (p.ComponentKey, p.ComponentForm)), wordOf) ?? set.Outcome;

    private static SeedReportList ToList(IEnumerable<string> items)
    {
        var all = items.ToList();

        return new SeedReportList { Total = all.Count, Items = all.Take(ListLimit).ToList() };
    }

    private static async Task<List<T>> Query<T>(IDbConnection connection, IDbTransaction transaction, string sql, CancellationToken token) =>
        (await connection.QueryAsync<T>(new CommandDefinition(sql, transaction: transaction, commandTimeout: 120, cancellationToken: token))).ToList();

    /// <summary>The stored confirmed and proposed sets by key, and the keys that hold a <c>vocab</c> row.</summary>
    private sealed class StoredSets
    {
        public Dictionary<string, CompositionExistingSet> Confirmed { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, CompositionExistingSet> Proposed { get; } = new(StringComparer.Ordinal);
        public HashSet<string> VocabKeys { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, IReadOnlyList<string>> ConfirmedComponents { get; } = new(StringComparer.Ordinal);

        public static StoredSets Build(IEnumerable<CheckRow> checks, IEnumerable<LinkRow> links)
        {
            var sets = new StoredSets();
            var byKey = links.GroupBy(l => (l.ParentKey, l.Status)).ToDictionary(g => g.Key, g => g.OrderBy(l => l.Position).ToList());

            foreach (var check in checks)
            {
                var parts = byKey.GetValueOrDefault((check.Key, check.Status)) ?? [];
                var set = new CompositionExistingSet(check.Source, check.Outcome, parts.Select(p => new CompositionExistingPart(p.ComponentKey, p.ComponentForm, p.Kind)).ToList());

                if (check.Status == StrongsComposition.Confirmed)
                {
                    sets.Confirmed[check.Key] = set;
                    sets.ConfirmedComponents[check.Key] = parts.Where(p => p.ComponentKey is not null).Select(p => p.ComponentKey!).Distinct(StringComparer.Ordinal).ToList();
                }
                else
                {
                    sets.Proposed[check.Key] = set;
                }

                if (check.Source == StrongsComposition.SourceVocab)
                {
                    sets.VocabKeys.Add(check.Key);
                }
            }

            return sets;
        }
    }

    public sealed class RootRow
    {
        public string Key { get; set; } = string.Empty;
        public string MainKey { get; set; } = string.Empty;
        public string Lang { get; set; } = string.Empty;
        public string Origin { get; set; } = string.Empty;
        public string? Prefixes { get; set; }
        public string[]? PrefixKeys { get; set; }
        public string? RootKey { get; set; }
        public string? RootLetters { get; set; }
    }

    private sealed class LexiconRow
    {
        public string Key { get; set; } = string.Empty;
        public int LanguageId { get; set; }
        public string Word { get; set; } = string.Empty;
    }

    private sealed class CheckRow
    {
        public string Key { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Outcome { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    private sealed class LinkRow
    {
        public string ParentKey { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public short Position { get; set; }
        public string? ComponentKey { get; set; }
        public string? ComponentForm { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }
}
