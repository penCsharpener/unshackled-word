using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Derived;

/// <summary>
/// Setup step <c>strongs-links</c>: fills <c>StrongsGreekHebrewLinks</c> (migration 0062) from the STEP lexicon text with <see cref="StrongsLinkBuilder"/>.
/// It runs after the lexicon import, so a fresh database gets the table in the same pass as the STEP data. The table is derived and small (a few hundred
/// rows), so every run replaces its own rows in one transaction (rows of source <c>strongs-dict</c>, written by <c>strongs-composition</c>, stay; a pair both steps find takes the text source): a failed run keeps the old rows, and running again after a STEP re-import (new lexicon ids) is safe.
/// </summary>
public sealed class StrongsLinkRunner : IRunner
{
    private const string SelectLexicon = """
        SELECT
             l."Id"                       AS "Id"
            ,l."LanguageId"               AS "LanguageId"
            ,l."Number"                   AS "Number"
            ,l."Extra"                    AS "Extra"
            ,l."OriginalWord"             AS "OriginalWord"
            ,l."OriginalWordNoDiacritics" AS "OriginalWordNoDiacritics"
            ,CASE WHEN l."Lexicon" LIKE '%Also named:%' OR l."Lexicon" LIKE '%(Heb.%' THEN l."Lexicon" END AS "Lexicon"
        FROM "unshackled-word"."StepStrongsLexicon" l
        """;

    private const string DeleteLinks = """
        DELETE FROM "unshackled-word"."StrongsGreekHebrewLinks"
        WHERE "Source" <> 'strongs-dict'
        """;

    private const string InsertLink = """
        INSERT INTO "unshackled-word"."StrongsGreekHebrewLinks" ("GreekLexiconId", "HebrewLexiconId", "Source")
        VALUES (@GreekLexiconId, @HebrewLexiconId, @Source)
        ON CONFLICT ("GreekLexiconId", "HebrewLexiconId") DO UPDATE SET "Source" = EXCLUDED."Source"
        """;

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ILogger<StrongsLinkRunner> _logger;

    public StrongsLinkRunner(IDbConnectionFactory connectionFactory, ILogger<StrongsLinkRunner> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        using var connection = await _connectionFactory.CreateDbConnectionAsync(token);
        var rows = (await connection.QueryAsync<StrongsLexiconRow>(new CommandDefinition(SelectLexicon, cancellationToken: token))).ToList();
        var links = StrongsLinkBuilder.Build(rows);
        if (links.Count == 0)
        {
            throw new InvalidOperationException($"No Greek/Hebrew Strong's link found in {rows.Count} lexicon entries; is the STEP lexicon imported?");
        }

        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync(new CommandDefinition(DeleteLinks, transaction: transaction, cancellationToken: token));
        await connection.ExecuteAsync(new CommandDefinition(InsertLink, links, transaction, cancellationToken: token));
        transaction.Commit();

        _logger.LogInformation("StrongsGreekHebrewLinks: {Count} links ({HebrewText} from the Hebrew text, {GreekText} from the Greek text, {Both} from both)",
            links.Count, links.Count(l => l.Source == StrongsLinkBuilder.HebrewText), links.Count(l => l.Source == StrongsLinkBuilder.GreekText), links.Count(l => l.Source == StrongsLinkBuilder.Both));
    }
}
