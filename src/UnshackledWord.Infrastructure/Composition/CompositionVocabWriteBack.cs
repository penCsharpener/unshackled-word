using System.Data;
using System.Text.Json;
using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Application.Features.Composition.Sync;
using UnshackledWord.Application.Features.Vocab;
using UnshackledWord.Application.Features.Vocab.Roots;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Vocab;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>
/// Composition to vocab roots (roadmap 0034.11, docs/roadmaps/0034-word-composition/07-vocab.md, section 4): fills or corrects the root of the main key of an active vocab entry
/// from the <b>confirmed</b> composition set of that key. The pure parts decide (<see cref="CompositionVocabTranslator"/>: set to root shape, <see cref="CompositionVocabComparer"/>:
/// insert, replace, unchanged, conflict). A write goes through the same audited path as a maintainer root edit (<see cref="VocabRootEditor.WriteRootAsync"/>: the rules of
/// <see cref="VocabRootAnswerValidator"/>, change kind <c>root</c> with the signed-in user, no <c>ContentVersion</c> bump); only the origin differs (human = <c>manual</c>, ai = <c>agent</c>,
/// text-parse = <c>prefill</c>). A set of the source <c>vocab</c> is never written back, a <c>manual</c> root is never touched, a different root is only replaced by a <c>human</c> set.
/// Idempotent (a second run writes nothing). One transaction; a dry run writes nothing and returns the same lists. Used by the maintainer job
/// (<c>POST api/maintainer/composition/to-vocab</c>) and the SeedDb verb <c>composition-to-vocab</c>.
/// </summary>
public sealed class CompositionVocabWriteBack
{
    public const string Kind = "composition";
    public const string Action = "vocabWriteBack";
    public const string PreviewAction = "vocabWriteBackPreview";

    /// <summary>Lists of the report; every item is a <see cref="WriteBackRow"/> as JSON (camelCase).</summary>
    public const string InsertedList = "inserted";
    public const string ReplacedList = "replaced";
    public const string ConflictList = "conflicts";
    public const string SkippedList = "skippedRows";

    private const int ListLimit = SeedStepReport.MaxListItems;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const string SelectLexicon = """
        SELECT l."StrongsKey"   AS "Key"
             , l."LanguageId"
             , l."OriginalWord" AS "Word"
        FROM "unshackled-word"."StepStrongsLexicon" l
        """;

    // the main key of every active entry (most occurrences, then the lowest key: as the view VocabEntryRoots and the editor) with its root row, if any
    private const string SelectMainKeys = """
        WITH main_keys AS
        (
            SELECT DISTINCT ON (vs."VocabEntryId")
                   vs."VocabEntryId"
                 , vs."Lang"
                 , vs."StrongsKey"
            FROM "unshackled-word"."VocabStrongs" vs
                JOIN "unshackled-word"."VocabEntries" e ON e."Id" = vs."VocabEntryId" AND e."RetiredAt" IS NULL
            ORDER BY vs."VocabEntryId", vs."Occurrences" DESC, vs."StrongsKey"
        )
        SELECT mk."StrongsKey"      AS "Key"
             , mk."Lang"::text      AS "Lang"
             , e."Id"               AS "EntryId"
             , e."Lemma"
             , e."ContentVersion"
             , er."VocabRootId"     AS "RootId"
             , er."Root"            AS "RootText"
             , er."RootStrongsKey"  AS "RootKey"
             , er."Prefixes"
             , er."PrefixKeys"
             , er."Origin"
        FROM main_keys mk
            JOIN "unshackled-word"."VocabEntries" e ON e."Id" = mk."VocabEntryId"
            LEFT JOIN "unshackled-word"."VocabEntryRoots" er ON er."VocabEntryId" = mk."VocabEntryId"
        """;

    private const string SelectEntryKeys = """
        SELECT vs."StrongsKey"
        FROM "unshackled-word"."VocabStrongs" vs
            JOIN "unshackled-word"."VocabEntries" e ON e."Id" = vs."VocabEntryId" AND e."RetiredAt" IS NULL
        """;

    private const string SelectChecks = """
        SELECT c."Key", c."Outcome", c."Source"
        FROM "unshackled-word"."StrongsCompositionChecks" c
        WHERE c."Status" = 'confirmed'
        """;

    private const string SelectLinks = """
        SELECT k."ParentKey", k."Position", k."ComponentKey", k."ComponentForm", k."Kind", k."Hedged"
        FROM "unshackled-word"."StrongsCompositionLinks" k
        WHERE k."Status" = 'confirmed'
        """;

    private readonly IDbConnectionFactory _connectionFactory;

    public CompositionVocabWriteBack(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>Runs in its own transaction; a dry run writes nothing. <paramref name="userId"/> is the maintainer (null for the CLI).</summary>
    public async Task<SeedStepReport> RunAsync(bool dryRun, int? userId, IProgress<string>? progress, CancellationToken token)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var report = await RunAsync(connection, transaction, dryRun, userId, progress, token);
        transaction.Commit();

        return report;
    }

    /// <summary>The same run on the caller's transaction (tests roll it back).</summary>
    public static async Task<SeedStepReport> RunAsync(IDbConnection connection, IDbTransaction transaction, bool dryRun, int? userId, IProgress<string>? progress, CancellationToken token = default)
    {
        progress?.Report(dryRun ? "Preview: nothing is written" : "Reading confirmed composition sets and vocab roots");

        var lexicon = (await Query<LexiconRow>(connection, transaction, SelectLexicon, token)).ToDictionary(r => r.Key, StringComparer.Ordinal);
        var mainKeys = (await Query<MainKeyRow>(connection, transaction, SelectMainKeys, token)).ToDictionary(r => r.Key, StringComparer.Ordinal);
        var entryKeys = (await Query<string>(connection, transaction, SelectEntryKeys, token)).ToHashSet(StringComparer.Ordinal);
        var checks = await Query<CheckRow>(connection, transaction, SelectChecks, token);
        var links = (await Query<LinkRow>(connection, transaction, SelectLinks, token)).ToLookup(l => l.ParentKey, StringComparer.Ordinal);

        var greek = await VocabRootRunRepository.LoadContextAsync(connection, transaction, 'G', token);
        var hebrew = await VocabRootRunRepository.LoadContextAsync(connection, transaction, 'H', token);

        string? WordOf(string key) => lexicon.TryGetValue(key, out var row) ? row.Word : null;
        int? LanguageOf(string key) => lexicon.TryGetValue(key, out var row) ? row.LanguageId : null;
        string? VerbOf(string key) => hebrew.HebrewVerbConsonants(key);

        var report = new SeedStepReport { Kind = Kind, Action = dryRun ? PreviewAction : Action };
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var lists = new Dictionary<string, List<WriteBackRow>>
        {
            [InsertedList] = [],
            [ReplacedList] = [],
            [ConflictList] = [],
            [SkippedList] = [],
        };

        void Count(string name) => counts[name] = counts.GetValueOrDefault(name) + 1;

        var candidates = 0;

        foreach (var check in checks.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            if (!mainKeys.TryGetValue(check.Key, out var entry))
            {
                // a set of a key without an active vocab entry: nothing to write to; of a variant key, the entry's root row belongs to its main key
                if (entryKeys.Contains(check.Key))
                {
                    Count("skipped");
                    Count("skip:" + CompositionVocabSkip.NotMainKey);
                }
                else
                {
                    Count("noVocabEntry");
                }

                continue;
            }

            if (check.Source == StrongsComposition.SourceVocab)
            {
                Count("fromVocab");

                continue;
            }

            candidates++;

            var track = entry.Lang[0];
            var set = new CompositionWriteBackSet(check.Key, check.Source, check.Outcome, links[check.Key].OrderBy(l => l.Position).Select(l => new CompositionPlanPart(l.Position, l.ComponentKey, l.ComponentForm, l.Kind, l.Hedged)).ToList());
            var word = entry.Lemma;
            var before = entry.RootId is null ? null : DescribeExisting(entry.Prefixes, entry.RootText!, entry.RootKey);

            void Skip(string reason, string? shown = null)
            {
                Count("skipped");
                Count("skip:" + reason);
                lists[SkippedList].Add(new WriteBackRow(check.Key, entry.EntryId, word, "skip", check.Source, before, shown, reason));
            }

            var translation = CompositionVocabTranslator.Translate(set, LanguageOf, VerbOf);

            if (translation.Shape is not { } shape)
            {
                Skip(translation.SkipReason!);

                continue;
            }

            var after = DescribeShape(shape, WordOf);
            var existing = entry.RootId is null
                ? null
                : new CompositionExistingRoot(entry.Origin!, entry.PrefixKeys ?? [], entry.RootKey, entry.RootText!);
            var decision = CompositionVocabComparer.Decide(check.Source, shape, existing);

            switch (decision.Action)
            {
                case CompositionVocabAction.Unchanged:
                    Count("unchanged");

                    continue;
                case CompositionVocabAction.Conflict:
                    Count("conflicts");
                    lists[ConflictList].Add(new WriteBackRow(check.Key, entry.EntryId, word, "conflict", check.Source, before, after, decision.Reason));

                    continue;
            }

            // the same rules as a maintainer edit: closed preposition list, root in the lexicon, prefix and root plausibly form the word
            var context = track == 'G' ? greek : hebrew;
            var input = new VocabRootInput(entry.EntryId, entry.Lemma, entry.Key, null, null, null);
            var answer = new VocabRootAnswerRow(entry.EntryId, shape.IsSimple, shape.PrefixKeys, shape.RootKey, track == 'H' ? shape.RootLetters : null, "high", null);
            var verdict = VocabRootAnswerValidator.Check(track, input, answer, context, false);

            if (verdict.Plan is not { } plan)
            {
                Skip(CompositionVocabSkip.Validator + (verdict.Reason ?? "not valid"), after);

                continue;
            }

            if (track == 'H' && shape.IsSimple && plan.RootKey != entry.Key)
            {
                Skip(CompositionVocabSkip.LemmaMismatch, after);

                continue;
            }

            var replace = decision.Action == CompositionVocabAction.Replace;

            if (!dryRun)
            {
                var (rootId, problem) = await VocabRootEditor.ResolveRootAsync(connection, transaction, track, null, plan, null, userId);

                if (rootId is null)
                {
                    Skip(CompositionVocabSkip.Validator + problem, after);

                    continue;
                }

                await VocabRootEditor.WriteRootAsync(connection, transaction, entry.EntryId, entry.ContentVersion, entry.Key, track, rootId.Value, plan, decision.Origin!, userId);
            }

            Count(replace ? "replaced" : "inserted");
            lists[replace ? ReplacedList : InsertedList].Add(new WriteBackRow(check.Key, entry.EntryId, word, replace ? "replace" : "insert", check.Source, before, after, null));
        }

        counts["candidates"] = candidates;
        report.Counts = counts.ToDictionary(c => c.Key, c => c.Value);

        foreach (var (name, rows) in lists)
        {
            report.Lists[name] = new SeedReportList { Total = rows.Count, Items = rows.Take(ListLimit).Select(r => JsonSerializer.Serialize(r, Json)).ToList() };
        }

        progress?.Report($"{candidates} confirmed sets with a vocab entry: {counts.GetValueOrDefault("inserted")} inserted, {counts.GetValueOrDefault("replaced")} replaced, {counts.GetValueOrDefault("conflicts")} conflicts");

        return report;
    }

    /// <summary>Reads an item of a report list back (the SeedDb verb prints it).</summary>
    public static WriteBackRow? ParseRow(string item) => JsonSerializer.Deserialize<WriteBackRow>(item, Json);

    private static string DescribeExisting(string? prefixes, string root, string? rootKey) => Describe(prefixes, root, rootKey);

    private static string Describe(string? prefixes, string root, string? rootKey) =>
        $"{(string.IsNullOrEmpty(prefixes) ? string.Empty : prefixes + " + ")}{root}{(rootKey is null ? string.Empty : " " + rootKey)}";

    private static string DescribeShape(CompositionRootShape shape, Func<string, string?> wordOf)
    {
        var prefixes = shape.PrefixKeys.Count == 0 ? null : string.Join(" + ", shape.PrefixKeys.Select(k => VocabRootPrefill.PrepositionDictionaryForm(k) ?? k));
        var root = shape.RootKey is { } key ? wordOf(key) ?? key : shape.RootLetters ?? string.Empty;

        return Describe(prefixes, shape.IsSimple && shape.RootKey is { } own ? wordOf(own) ?? own : root, shape.RootKey);
    }

    private static async Task<List<T>> Query<T>(IDbConnection connection, IDbTransaction transaction, string sql, CancellationToken token) =>
        (await connection.QueryAsync<T>(new CommandDefinition(sql, transaction: transaction, commandTimeout: 120, cancellationToken: token))).ToList();

    /// <summary>One line of the preview or result: the key, its vocab entry (for the editor link), the word, the action, the source of the set, the root before and after and the reason.</summary>
    public sealed record WriteBackRow(string Key, int EntryId, string Word, string Action, string Source, string? Before, string? After, string? Reason);

    private sealed class LexiconRow
    {
        public string Key { get; set; } = string.Empty;
        public int LanguageId { get; set; }
        public string Word { get; set; } = string.Empty;
    }

    private sealed class MainKeyRow
    {
        public string Key { get; set; } = string.Empty;
        public string Lang { get; set; } = string.Empty;
        public int EntryId { get; set; }
        public string Lemma { get; set; } = string.Empty;
        public int ContentVersion { get; set; }
        public int? RootId { get; set; }
        public string? RootText { get; set; }
        public string? RootKey { get; set; }
        public string? Prefixes { get; set; }
        public string[]? PrefixKeys { get; set; }
        public string? Origin { get; set; }
    }

    private sealed class CheckRow
    {
        public string Key { get; set; } = string.Empty;
        public string Outcome { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    private sealed class LinkRow
    {
        public string ParentKey { get; set; } = string.Empty;
        public short Position { get; set; }
        public string? ComponentKey { get; set; }
        public string? ComponentForm { get; set; }
        public string Kind { get; set; } = string.Empty;
        public bool Hedged { get; set; }
    }
}
