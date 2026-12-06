using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Derived;

/// <summary>What a run did (or, for a dry run, would do): the diff to the stored <c>text-parse</c> rows and the builder report.</summary>
public sealed record StrongsCompositionRunResult(bool DryRun, StrongsCompositionDiff Diff, StrongsCompositionReport Report, int LexiconEntries, int DictionaryEntries, int BuilderLinks, int BuilderChecks)
{
    /// <summary>Up to <paramref name="perReason"/> skipped entries per reason, in builder order, for the dry-run output.</summary>
    public IReadOnlyList<CompositionSkipped> SkippedExamples(int perReason = 5)
        => [.. Report.Skipped.GroupBy(s => s.Reason, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).SelectMany(g => g.Take(perReason))];
}

/// <summary>
/// Setup step <c>strongs-composition</c> (roadmap 0034.7): runs the pure <see cref="StrongsCompositionBuilder"/> over <c>StepStrongsLexicon</c> and
/// <c>StrongsDictionary</c> and replaces, in ONE transaction, only the confirmed <c>text-parse</c> rows of <c>StrongsCompositionLinks</c> and
/// <c>StrongsCompositionChecks</c>. Sets of another source (human, ai, vocab) and all proposed rows stay; a key that holds a confirmed set of a higher source is not
/// written (<see cref="StrongsCompositionMerge"/>). Only keys whose set differs are touched, so a second run changes nothing.
/// <para>
/// The Greek/Hebrew pairs of the dictionary ("of Hebrew origin (H05467)") go into <c>StrongsGreekHebrewLinks</c> with source <c>strongs-dict</c>. Order: this step
/// runs after <c>strongs-links</c> in a normal run (both only need the lexicon); a pair that <c>strongs-links</c> already holds keeps its source and is not written again,
/// and <c>strongs-links</c> deletes only its own rows and upserts over a <c>strongs-dict</c> row, so the two steps can run in any order and repeatedly.
/// </para>
/// </summary>
public sealed class StrongsCompositionRunner : IRunner
{
    private const string SelectLexicon = """
        SELECT
             l."Id"                       AS "Id"
            ,l."StrongsKey"               AS "Key"
            ,l."LanguageId"               AS "LanguageId"
            ,l."Number"                   AS "Number"
            ,l."Extra"                    AS "Extra"
            ,COALESCE(l."OriginalWord", '')              AS "OriginalWord"
            ,COALESCE(l."OriginalWordNoDiacritics", '')  AS "OriginalWordNoDiacritics"
            ,l."Gloss"                    AS "Gloss"
            ,l."Lexicon"                  AS "Lexicon"
        FROM "unshackled-word"."StepStrongsLexicon" l
        ORDER BY l."Id"
        """;

    private const string SelectDictionary = """
        SELECT
             d."Key"        AS "Key"
            ,d."Lemma"      AS "Lemma"
            ,d."Translit"   AS "Translit"
            ,d."Derivation" AS "Derivation"
            ,d."StrongsDef" AS "StrongsDef"
            ,d."KjvDef"     AS "KjvDef"
        FROM "unshackled-word"."StrongsDictionary" d
        ORDER BY d."Key"
        """;

    private const string SelectChecks = """
        SELECT c."Key", c."Outcome", c."Source"
        FROM "unshackled-word"."StrongsCompositionChecks" c
        WHERE c."Status" = 'confirmed'
        """;

    private const string SelectLinks = """
        SELECT l."ParentKey", l."ComponentKey", l."ComponentForm", l."Kind", l."Position", l."Hedged", l."Source"
        FROM "unshackled-word"."StrongsCompositionLinks" l
        WHERE l."Status" = 'confirmed'
        """;

    private const string SelectPairs = """
        SELECT p."GreekLexiconId" AS "GreekId", p."HebrewLexiconId" AS "HebrewId", p."Source"
        FROM "unshackled-word"."StrongsGreekHebrewLinks" p
        """;

    // text-parse only: even a wrong key list can never delete a human, ai or vocab row
    private const string DeleteLinks = """
        DELETE FROM "unshackled-word"."StrongsCompositionLinks"
        WHERE "Status" = 'confirmed' AND "Source" = 'text-parse' AND "ParentKey" = ANY(@Keys)
        """;

    private const string DeleteChecks = """
        DELETE FROM "unshackled-word"."StrongsCompositionChecks"
        WHERE "Status" = 'confirmed' AND "Source" = 'text-parse' AND "Key" = ANY(@Keys)
        """;

    private const string InsertCheck = """
        INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source", "UserId", "UpdatedAt")
        VALUES (@Key, 'confirmed', @Outcome, 'text-parse', NULL, now())
        """;

    private const string InsertLink = """
        INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Hedged", "Source", "UserId", "UpdatedAt")
        VALUES (@ParentKey, 'confirmed', @Position, @ComponentKey, @ComponentForm, @Kind, @Hedged, 'text-parse', NULL, now())
        """;

    private const string DeletePairs = """
        DELETE FROM "unshackled-word"."StrongsGreekHebrewLinks"
        WHERE "Source" = 'strongs-dict' AND "GreekLexiconId" = @GreekId AND "HebrewLexiconId" = @HebrewId
        """;

    private const string InsertPair = """
        INSERT INTO "unshackled-word"."StrongsGreekHebrewLinks" ("GreekLexiconId", "HebrewLexiconId", "Source")
        VALUES (@GreekId, @HebrewId, 'strongs-dict')
        ON CONFLICT ("GreekLexiconId", "HebrewLexiconId") DO NOTHING
        """;

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ILogger<StrongsCompositionRunner> _logger;

    public StrongsCompositionRunner(IDbConnectionFactory connectionFactory, ILogger<StrongsCompositionRunner> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default) => await RunAsync(false, token);

    /// <summary>Builds and merges; with <paramref name="dryRun"/> nothing is written and the result is the diff a real run would apply.</summary>
    public async Task<StrongsCompositionRunResult> RunAsync(bool dryRun, CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var lexicon = (await connection.QueryAsync<CompositionLexiconRow>(new CommandDefinition(SelectLexicon, transaction: transaction, cancellationToken: token))).ToList();
        var dictionary = (await connection.QueryAsync<StrongsDictionaryEntry>(new CommandDefinition(SelectDictionary, transaction: transaction, cancellationToken: token))).ToList();
        if (lexicon.Count == 0)
        {
            throw new InvalidOperationException("The STEP lexicon is empty; run step-lexicon first.");
        }

        if (dictionary.Count == 0)
        {
            throw new InvalidOperationException("StrongsDictionary is empty; run strongs-dictionary first.");
        }

        var result = StrongsCompositionBuilder.Build(lexicon, dictionary);
        var checks = (await connection.QueryAsync<ExistingCompositionCheck>(new CommandDefinition(SelectChecks, transaction: transaction, cancellationToken: token))).ToList();
        var links = (await connection.QueryAsync<ExistingCompositionLink>(new CommandDefinition(SelectLinks, transaction: transaction, cancellationToken: token))).ToList();
        var pairs = (await connection.QueryAsync<ExistingLanguagePair>(new CommandDefinition(SelectPairs, transaction: transaction, cancellationToken: token))).ToList();

        var diff = StrongsCompositionMerge.Plan(result, checks, links);
        StrongsCompositionMerge.PlanPairs(diff, result.Pairs, lexicon.ToDictionary(r => r.Key, r => r.Id, StringComparer.Ordinal), pairs);

        if (!dryRun && diff.Changes > 0)
        {
            await ApplyAsync(connection, transaction, diff, token);
        }

        if (dryRun || diff.Changes == 0)
        {
            transaction.Rollback();
        }
        else
        {
            transaction.Commit();
        }

        _logger.LogInformation(
            "{Mode} strongs-composition: {Added} added, {Changed} changed, {Removed} removed, {Unchanged} unchanged keys; {Protected} protected by a higher source; pairs +{PairsAdded} -{PairsRemoved}",
            dryRun ? "Dry run" : "Ran", diff.Added.Count, diff.Changed.Count, diff.Removed.Count, diff.Unchanged, diff.ProtectedKeys.Count, diff.PairsToInsert.Count, diff.PairsToDelete.Count);

        return new StrongsCompositionRunResult(dryRun, diff, result.Report, lexicon.Count, dictionary.Count, result.Links.Count, result.Checks.Count);
    }

    private static async Task ApplyAsync(System.Data.IDbConnection connection, System.Data.IDbTransaction transaction, StrongsCompositionDiff diff, CancellationToken token)
    {
        var keys = diff.KeysToDelete.ToArray();
        if (keys.Length > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(DeleteLinks, new { Keys = keys }, transaction, cancellationToken: token));
            await connection.ExecuteAsync(new CommandDefinition(DeleteChecks, new { Keys = keys }, transaction, cancellationToken: token));
        }

        if (diff.ChecksToInsert.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(InsertCheck, diff.ChecksToInsert.Select(c => new { c.Key, c.Outcome }), transaction, cancellationToken: token));
        }

        if (diff.LinksToInsert.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(InsertLink, diff.LinksToInsert.Select(l => new { l.ParentKey, l.Position, l.ComponentKey, l.ComponentForm, l.Kind, l.Hedged }), transaction, cancellationToken: token));
        }

        if (diff.PairsToDelete.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(DeletePairs, diff.PairsToDelete, transaction, cancellationToken: token));
        }

        if (diff.PairsToInsert.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(InsertPair, diff.PairsToInsert, transaction, cancellationToken: token));
        }
    }
}
