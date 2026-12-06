using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition.Agent;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>What a run loads once: the whole lexicon index (for candidates), the entries of the run's language with their check rows, and the validator lookups.</summary>
public sealed class CompositionRunData
{
    public required int LanguageId { get; init; }
    public required CompositionLexiconIndex Index { get; init; }
    public required IReadOnlyList<CompositionSelectable> Selectables { get; init; }
    public required CompositionValidationContext Validation { get; init; }
}

/// <summary>The per-batch inputs of the entries to ask (<see cref="CompositionRunRepository.LoadInputsAsync"/>).</summary>
public sealed record CompositionInputRequest(IReadOnlyList<string> Keys, bool IncludeChecked);

/// <summary>An accepted answer was written, or left alone because the entry changed since the selection.</summary>
public enum CompositionWriteStatus
{
    Written,
    Skipped,
}

/// <summary>Reads and writes of the composition agent run (roadmap 0034.9): selection, per-batch inputs, proposed rows and the run report. Never writes a confirmed row.</summary>
public sealed class CompositionRunRepository
{
    private const string SelectLexicon = """
        SELECT l."StrongsKey"       AS "Key"
             , l."LanguageId"
             , l."OriginalWord"     AS "Word"
             , l."Transliteration"
             , l."Gloss"
             , l."Morphology"
        FROM "unshackled-word"."StepStrongsLexicon" l
        ORDER BY l."Id"
        """;

    private const string SelectChecks = """
        SELECT c."Key"
             , c."Status"
             , c."Source"
        FROM "unshackled-word"."StrongsCompositionChecks" c
            JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = c."Key"
        WHERE l."LanguageId" = @LanguageId
        """;

    private const string SelectConfirmedComponents = """
        SELECT k."ParentKey"
             , k."ComponentKey"
        FROM "unshackled-word"."StrongsCompositionLinks" k
        WHERE 1=1
            AND k."Status" = 'confirmed'
            AND k."ComponentKey" IS NOT NULL
        """;

    private const string SelectLexiconText = """
        SELECT l."StrongsKey" AS "Key"
             , l."Lexicon"
        FROM "unshackled-word"."StepStrongsLexicon" l
        WHERE l."StrongsKey" = ANY(@Keys)
        """;

    private const string SelectDictionary = """
        SELECT d."Key"
             , d."Derivation"
             , d."StrongsDef"
        FROM "unshackled-word"."StrongsDictionary" d
        WHERE d."Key" = ANY(@Keys)
        """;

    private const string SelectVocab = """
        SELECT sr."StrongsKey"  AS "Key"
             , r."StrongsKey"   AS "RootKey"
             , sr."PrefixKeys"
             , pr."StrongsKey"  AS "ParentRootKey"
        FROM "unshackled-word"."VocabStrongsRoots" sr
            JOIN "unshackled-word"."VocabRoots" r ON r."Id" = sr."VocabRootId"
            LEFT JOIN "unshackled-word"."VocabRoots" pr ON pr."Id" = r."ParentRootId"
        WHERE sr."StrongsKey" = ANY(@Keys)
        """;

    // 0034.10: tier 1 = FrequencyRank of the vocab entry of the key, tier 2 = occurrences of the stats snapshot (07-vocab.md, "Priority"); computed per run, never stored
    private const string SelectPriority = """
        SELECT l."StrongsKey"           AS "Key"
             , ve."FrequencyRank"       AS "Rank"
             , st."Occurrences"
        FROM "unshackled-word"."StepStrongsLexicon" l
            LEFT JOIN "unshackled-word"."VocabStrongs" vs ON vs."Lang" = CASE WHEN l."LanguageId" = 2 THEN 'G' ELSE 'H' END AND vs."StrongsKey" = l."StrongsKey"
            LEFT JOIN "unshackled-word"."VocabEntries" ve ON ve."Id" = vs."VocabEntryId" AND ve."RetiredAt" IS NULL
            LEFT JOIN "unshackled-word"."StatsStrongs" st ON st."Lang" = CASE WHEN l."LanguageId" = 2 THEN 'G' ELSE 'H' END AND st."StrongsKey" = l."StrongsKey"
        WHERE 1=1
            AND l."LanguageId" = @LanguageId
            AND (ve."FrequencyRank" IS NOT NULL OR st."Occurrences" > 0)
        """;

    // the other keys of the vocab root family of the entry keys (root row, or the root's own key), with their rank for the order
    private const string SelectFamily = """
        SELECT me."StrongsKey"      AS "Key"
             , m."StrongsKey"       AS "SiblingKey"
             , ve."FrequencyRank"   AS "Rank"
             , st."Occurrences"
        FROM "unshackled-word"."VocabStrongsRoots" me
            CROSS JOIN LATERAL
            (
                SELECT x."StrongsKey"
                FROM "unshackled-word"."VocabStrongsRoots" x
                WHERE x."Lang" = me."Lang" AND x."VocabRootId" = me."VocabRootId" AND x."StrongsKey" <> me."StrongsKey"
                UNION
                SELECT r."StrongsKey"
                FROM "unshackled-word"."VocabRoots" r
                WHERE r."Id" = me."VocabRootId" AND r."StrongsKey" IS NOT NULL AND r."StrongsKey" <> me."StrongsKey"
            ) m
            LEFT JOIN "unshackled-word"."VocabStrongs" vs ON vs."Lang" = me."Lang" AND vs."StrongsKey" = m."StrongsKey"
            LEFT JOIN "unshackled-word"."VocabEntries" ve ON ve."Id" = vs."VocabEntryId" AND ve."RetiredAt" IS NULL
            LEFT JOIN "unshackled-word"."StatsStrongs" st ON st."Lang" = me."Lang" AND st."StrongsKey" = m."StrongsKey"
        WHERE me."StrongsKey" = ANY(@Keys)
        """;

    private const string SelectConfirmedChecks = """
        SELECT c."Key"
             , c."Outcome"
             , c."Source"
        FROM "unshackled-word"."StrongsCompositionChecks" c
        WHERE c."Status" = 'confirmed' AND c."Key" = ANY(@Keys)
        """;

    private const string SelectConfirmedLinks = """
        SELECT k."ParentKey"
             , k."Position"
             , k."ComponentKey"
             , k."ComponentForm"
             , k."Kind"
        FROM "unshackled-word"."StrongsCompositionLinks" k
        WHERE k."Status" = 'confirmed' AND k."ParentKey" = ANY(@Keys)
        """;

    // A human check row (either status) or, without the option "Geprüfte erneut prüfen", any check row since the selection blocks the write.
    private const string SelectBlocked = """
        SELECT EXISTS
        (
            SELECT 1
            FROM "unshackled-word"."StrongsCompositionChecks" c
            WHERE 1=1
                AND c."Key" = @Key
                AND (c."Source" = 'human' OR NOT @IncludeChecked OR (c."Status" = 'proposed' AND c."Source" <> 'ai'))
        )
        """;

    private const string DeleteProposedLinks = """
        DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" = @Key AND "Status" = 'proposed'
        """;

    private const string DeleteProposedCheck = """
        DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" = @Key AND "Status" = 'proposed'
        """;

    private const string InsertCheck = """
        INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "AgentRunId", "UserId", "Note", "UpdatedAt")
        VALUES (@Key, 'proposed', @Outcome, 'ai', @RunId, @UserId, @Note, now())
        """;

    private const string InsertLink = """
        INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Hedged", "Source", "AgentRunId", "UserId", "UpdatedAt")
        VALUES (@Key, 'proposed', @Position, @ComponentKey, @ComponentForm, @Kind, @Hedged, 'ai', @RunId, @UserId, now())
        """;

    private const string UpsertItem = """
        INSERT INTO "unshackled-word"."StrongsCompositionRunItems" ("AgentRunId", "Key", "Kind", "Reason", "Answer")
        VALUES (@RunId, @Key, @Kind, @Reason, @Answer)
        ON CONFLICT ("AgentRunId", "Key") DO UPDATE
            SET "Kind"      = EXCLUDED."Kind"
              , "Reason"    = EXCLUDED."Reason"
              , "Answer"    = EXCLUDED."Answer"
              , "CreatedAt" = now()
        """;

    private const string DeleteItem = """
        DELETE FROM "unshackled-word"."StrongsCompositionRunItems" WHERE "AgentRunId" = @RunId AND "Key" = @Key
        """;

    private const string SelectProposedKeys = """
        SELECT c."Key" FROM "unshackled-word"."StrongsCompositionChecks" c WHERE c."Status" = 'proposed' AND c."AgentRunId" = @RunId
        """;

    private const string SelectItems = """
        SELECT i."Key"
             , COALESCE(l."OriginalWord", '') AS "Lemma"
             , i."Kind"
             , i."Reason"
             , i."Answer"
        FROM "unshackled-word"."StrongsCompositionRunItems" i
            LEFT JOIN "unshackled-word"."StepStrongsLexicon" l ON l."StrongsKey" = i."Key"
        WHERE i."AgentRunId" = @RunId
        ORDER BY CASE i."Kind" WHEN 'rejected' THEN 0 ELSE 1 END, i."Key"
        """;

    private readonly IDbConnectionFactory _connectionFactory;

    public CompositionRunRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>Loads the run data of one lexicon language (<see cref="CompositionLanguage"/>): the index over all languages, the language's entries with their checks and the confirmed components.</summary>
    public async Task<CompositionRunData> LoadAsync(int languageId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var lexicon = (await connection.QueryAsync<LexiconRow>(new CommandDefinition(SelectLexicon, commandTimeout: 120, cancellationToken: token)))
            .Select(r => new CompositionLexiconEntry(r.Key, r.LanguageId, r.Word, r.Transliteration, r.Gloss, r.Morphology))
            .ToList();
        var checks = (await connection.QueryAsync<CheckRow>(new CommandDefinition(SelectChecks, new { LanguageId = languageId }, cancellationToken: token)))
            .GroupBy(c => c.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<CompositionCheckRef>)g.Select(c => new CompositionCheckRef(c.Status, c.Source)).ToList(), StringComparer.Ordinal);
        var components = (await connection.QueryAsync<ComponentRow>(new CommandDefinition(SelectConfirmedComponents, cancellationToken: token)))
            .GroupBy(c => c.ParentKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(c => c.ComponentKey).Distinct(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

        var priorities = (await connection.QueryAsync<PriorityRow>(new CommandDefinition(SelectPriority, new { LanguageId = languageId }, commandTimeout: 120, cancellationToken: token)))
            .ToDictionary(r => r.Key, r => CompositionPriority.Of(r.Rank, r.Occurrences), StringComparer.Ordinal);

        var selectables = lexicon
            .Where(e => e.LanguageId == languageId)
            .Select(e => new CompositionSelectable(e.Key, e.LanguageId, CompositionProperName.Is(e.Morphology), checks.GetValueOrDefault(e.Key) ?? [], priorities.GetValueOrDefault(e.Key)))
            .ToList();

        return new CompositionRunData
        {
            LanguageId = languageId,
            Index = new CompositionLexiconIndex(lexicon),
            Selectables = selectables,
            Validation = new CompositionValidationContext(lexicon.Select(e => new CompositionLexiconKey(e.Key, e.LanguageId)), components),
        };
    }

    /// <summary>Loads the inputs of the given entries (lexicon text, dictionary text, vocab hints and, with the option, the confirmed set), in the order of <paramref name="request"/>.</summary>
    public async Task<IReadOnlyList<CompositionInput>> LoadInputsAsync(CompositionRunData data, CompositionInputRequest request, IReadOnlyDictionary<string, string>? problems = null, CancellationToken token = default)
    {
        var keys = request.Keys.ToArray();
        var baseKeys = keys.Select(BaseKey).Where(k => k is not null).Distinct(StringComparer.Ordinal).ToArray();

        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var texts = (await connection.QueryAsync<LexiconTextRow>(new CommandDefinition(SelectLexiconText, new { Keys = keys }, cancellationToken: token))).ToDictionary(r => r.Key, r => r.Lexicon, StringComparer.Ordinal);
        var dictionary = (await connection.QueryAsync<DictionaryRow>(new CommandDefinition(SelectDictionary, new { Keys = baseKeys }, cancellationToken: token))).ToDictionary(r => r.Key, r => new CompositionDictionaryText(r.Derivation, r.StrongsDef), StringComparer.Ordinal);
        var vocab = (await connection.QueryAsync<VocabRow>(new CommandDefinition(SelectVocab, new { Keys = keys }, cancellationToken: token)))
            .GroupBy(r => r.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new CompositionVocabHint(g.First().RootKey, g.First().PrefixKeys ?? [], g.First().ParentRootKey), StringComparer.Ordinal);

        var confirmed = new Dictionary<string, StrongsCompositionCheckDbo>(StringComparer.Ordinal);
        var links = new Dictionary<string, List<StrongsCompositionLinkDbo>>(StringComparer.Ordinal);

        if (request.IncludeChecked)
        {
            foreach (var row in await connection.QueryAsync<ConfirmedCheckRow>(new CommandDefinition(SelectConfirmedChecks, new { Keys = keys }, cancellationToken: token)))
            {
                confirmed[row.Key] = new StrongsCompositionCheckDbo { Key = row.Key, Status = StrongsComposition.Confirmed, Outcome = row.Outcome, Source = row.Source };
            }

            foreach (var row in await connection.QueryAsync<ConfirmedLinkRow>(new CommandDefinition(SelectConfirmedLinks, new { Keys = keys }, cancellationToken: token)))
            {
                if (!links.TryGetValue(row.ParentKey, out var list))
                {
                    links[row.ParentKey] = list = [];
                }

                list.Add(new StrongsCompositionLinkDbo { ParentKey = row.ParentKey, Position = row.Position, ComponentKey = row.ComponentKey, ComponentForm = row.ComponentForm, Kind = row.Kind, Status = StrongsComposition.Confirmed });
            }
        }

        var siblings = await LoadSiblingsAsync(connection, data, keys, token);
        var inputs = new List<CompositionInput>();

        foreach (var key in keys)
        {
            if (!data.Index.TryGet(key, out var entry))
            {
                continue;
            }

            var existing = confirmed.TryGetValue(key, out var check) ? CompositionInputBuilder.ExistingOf(check, links.GetValueOrDefault(key) ?? []) : null;
            var baseKey = BaseKey(key);

            var input = CompositionInputBuilder.Build(
                entry,
                texts.GetValueOrDefault(key),
                baseKey is not null ? dictionary.GetValueOrDefault(baseKey) : null,
                vocab.GetValueOrDefault(key),
                existing,
                data.Index,
                problems?.GetValueOrDefault(key));

            inputs.Add(siblings.TryGetValue(key, out var family) ? input with { Siblings = family } : input);
        }

        return inputs;
    }

    /// <summary>
    /// Root siblings (07-vocab.md, section 3): up to 8 other keys of the entry's vocab root family, most frequent first, each with its confirmed composition as text.
    /// Only keys with a vocab root row have a family; a key without one gets none.
    /// </summary>
    private static async Task<Dictionary<string, IReadOnlyList<CompositionSibling>>> LoadSiblingsAsync(System.Data.IDbConnection connection, CompositionRunData data, string[] keys, CancellationToken token)
    {
        var rows = (await connection.QueryAsync<FamilyRow>(new CommandDefinition(SelectFamily, new { Keys = keys }, cancellationToken: token))).ToList();

        if (rows.Count == 0)
        {
            return [];
        }

        // the cut of 8 per entry is applied before the sets are loaded, so a large family does not load hundreds of sets
        var perEntry = rows
            .GroupBy(r => r.Key, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.Where(r => data.Index.TryGet(r.SiblingKey, out _))
                    .OrderBy(r => CompositionPriority.Of(r.Rank, r.Occurrences) ?? long.MaxValue)
                    .ThenBy(r => r.SiblingKey, StringComparer.Ordinal)
                    .Take(CompositionPackage.MaxSiblings)
                    .ToList(),
                StringComparer.Ordinal);
        var siblingKeys = perEntry.Values.SelectMany(l => l).Select(r => r.SiblingKey).Distinct(StringComparer.Ordinal).ToArray();
        var sets = (await connection.QueryAsync<ConfirmedLinkRow>(new CommandDefinition(SelectConfirmedLinks, new { Keys = siblingKeys }, cancellationToken: token)))
            .GroupBy(r => r.ParentKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(r => r.Position).Select(r => (r.ComponentKey, r.ComponentForm)).ToList(), StringComparer.Ordinal);

        string? WordOf(string key) => data.Index.TryGet(key, out var entry) ? entry.Word : null;

        return perEntry.ToDictionary(
            p => p.Key,
            p => CompositionSiblings.Build(
                p.Key,
                p.Value.Select(r =>
                {
                    data.Index.TryGet(r.SiblingKey, out var entry);

                    return new CompositionFamilyMember(r.SiblingKey, entry!.Word, entry.Gloss, CompositionPriority.Of(r.Rank, r.Occurrences), sets.TryGetValue(r.SiblingKey, out var parts) ? CompositionSiblings.Render(parts, WordOf) : null);
                })),
            StringComparer.Ordinal);
    }

    /// <summary>The dictionary key of a STEP key: letter and the number padded to four digits, without the STEP letter (<c>G3624G</c> → <c>G3624</c>).</summary>
    public static string? BaseKey(string key) =>
        CompositionLexiconIndex.TryNumber(key, out var letter, out var number) ? $"{letter}{number:D4}" : null;

    /// <summary>
    /// Writes an accepted answer as the proposed check row and proposed links of the key in one transaction (a former proposal of the key is replaced).
    /// Never touches a confirmed row; skips the write when a <c>human</c> row exists or, without <paramref name="includeChecked"/>, when any check row appeared since the selection.
    /// </summary>
    public async Task<CompositionWriteStatus> WriteProposalAsync(int runId, int? aiUserId, string key, CompositionPlan plan, bool includeChecked, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        if (await connection.ExecuteScalarAsync<bool>(new CommandDefinition(SelectBlocked, new { Key = key, IncludeChecked = includeChecked }, transaction, cancellationToken: token)))
        {
            transaction.Rollback();

            return CompositionWriteStatus.Skipped;
        }

        await connection.ExecuteAsync(new CommandDefinition(DeleteProposedLinks, new { Key = key }, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(DeleteProposedCheck, new { Key = key }, transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(InsertCheck, new { Key = key, plan.Outcome, RunId = runId, UserId = aiUserId, plan.Note }, transaction, cancellationToken: token));

        foreach (var part in plan.Parts)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                InsertLink,
                new { Key = key, Position = (short)part.Position, part.ComponentKey, part.ComponentForm, part.Kind, part.Hedged, RunId = runId, UserId = aiUserId },
                transaction,
                cancellationToken: token));
        }

        transaction.Commit();

        return CompositionWriteStatus.Written;
    }

    /// <summary>Keys this run already proposed; a resumed run (with the option "Geprüfte erneut prüfen") does not ask them again.</summary>
    public async Task<IReadOnlySet<string>> GetProposedKeysAsync(int runId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        return (await connection.QueryAsync<string>(new CommandDefinition(SelectProposedKeys, new { RunId = runId }, cancellationToken: token))).ToHashSet(StringComparer.Ordinal);
    }

    public async Task SetItemAsync(int runId, string key, string kind, string reason, string? answer, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        await connection.ExecuteAsync(new CommandDefinition(UpsertItem, new { RunId = runId, Key = key, Kind = kind, Reason = reason, Answer = answer }, cancellationToken: token));
    }

    /// <summary>A written entry no longer belongs in the report of a resumed run.</summary>
    public async Task ClearItemAsync(int runId, string key, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);

        await connection.ExecuteAsync(new CommandDefinition(DeleteItem, new { RunId = runId, Key = key }, cancellationToken: token));
    }

    public async Task<CompositionRunReportResponse> GetReportAsync(int runId, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var items = (await connection.QueryAsync<CompositionRunItem>(new CommandDefinition(SelectItems, new { RunId = runId }, cancellationToken: token))).ToList();

        return new CompositionRunReportResponse
        {
            RunId = runId,
            Rejected = items.Count(i => i.Kind == "rejected"),
            Flagged = items.Count(i => i.Kind == "flagged"),
            Items = items,
        };
    }

    private sealed class LexiconRow
    {
        public string Key { get; set; } = string.Empty;
        public int LanguageId { get; set; }
        public string Word { get; set; } = string.Empty;
        public string? Transliteration { get; set; }
        public string? Gloss { get; set; }
        public string? Morphology { get; set; }
    }

    private sealed class PriorityRow
    {
        public string Key { get; set; } = string.Empty;
        public int? Rank { get; set; }
        public int? Occurrences { get; set; }
    }

    private sealed class FamilyRow
    {
        public string Key { get; set; } = string.Empty;
        public string SiblingKey { get; set; } = string.Empty;
        public int? Rank { get; set; }
        public int? Occurrences { get; set; }
    }

    private sealed class CheckRow
    {
        public string Key { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    private sealed class ComponentRow
    {
        public string ParentKey { get; set; } = string.Empty;
        public string ComponentKey { get; set; } = string.Empty;
    }

    private sealed class LexiconTextRow
    {
        public string Key { get; set; } = string.Empty;
        public string? Lexicon { get; set; }
    }

    private sealed class DictionaryRow
    {
        public string Key { get; set; } = string.Empty;
        public string? Derivation { get; set; }
        public string? StrongsDef { get; set; }
    }

    private sealed class VocabRow
    {
        public string Key { get; set; } = string.Empty;
        public string? RootKey { get; set; }
        public string[]? PrefixKeys { get; set; }
        public string? ParentRootKey { get; set; }
    }

    private sealed class ConfirmedCheckRow
    {
        public string Key { get; set; } = string.Empty;
        public string Outcome { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    private sealed class ConfirmedLinkRow
    {
        public string ParentKey { get; set; } = string.Empty;
        public short Position { get; set; }
        public string? ComponentKey { get; set; }
        public string? ComponentForm { get; set; }
        public string Kind { get; set; } = string.Empty;
    }
}
