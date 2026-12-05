using Dapper;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Composition;

namespace UnshackledWord.Infrastructure.Composition;

/// <summary>
/// Dapper access to <c>StrongsDictionary</c> (roadmap 0034.5, migration 0063). A load deletes all rows and inserts the entries in batches of
/// <see cref="BatchSize"/> from unnested arrays, in one transaction, so a failed import leaves the old rows.
/// </summary>
public sealed class StrongsDictionaryRepository : IStrongsDictionaryRepository
{
    public const int BatchSize = 5_000;

    private readonly IDbConnectionFactory _factory;

    public StrongsDictionaryRepository(IDbConnectionFactory factory)
    {
        _factory = factory;
    }

    public async Task<string?> GetImportedCommitAsync(CancellationToken token = default)
    {
        const string sql = """
                           SELECT min(d."Commit")
                           FROM "unshackled-word"."StrongsDictionary" d
                           HAVING count(DISTINCT d."Commit") = 1
                           """;

        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(sql, cancellationToken: token));
    }

    public async Task<int> ReplaceAsync(string commit, IReadOnlyList<StrongsDictionaryEntry> entries, CancellationToken token = default)
    {
        const string delete = """DELETE FROM "unshackled-word"."StrongsDictionary" """;
        const string insert = """
                              INSERT INTO "unshackled-word"."StrongsDictionary" ("Key", "Lemma", "Translit", "Derivation", "StrongsDef", "KjvDef", "Commit")
                              SELECT u."Key", u."Lemma", u."Translit", u."Derivation", u."StrongsDef", u."KjvDef", @Commit
                              FROM unnest(@Keys, @Lemmas, @Translits, @Derivations, @StrongsDefs, @KjvDefs)
                                       AS u("Key", "Lemma", "Translit", "Derivation", "StrongsDef", "KjvDef")
                              """;

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        await connection.ExecuteAsync(new CommandDefinition(delete, transaction: transaction, cancellationToken: token));

        var inserted = 0;
        foreach (var batch in entries.Chunk(BatchSize))
        {
            inserted += await connection.ExecuteAsync(new CommandDefinition(insert, new
            {
                Commit = commit,
                Keys = batch.Select(e => e.Key).ToArray(),
                Lemmas = batch.Select(e => e.Lemma).ToArray(),
                Translits = batch.Select(e => e.Translit).ToArray(),
                Derivations = batch.Select(e => e.Derivation).ToArray(),
                StrongsDefs = batch.Select(e => e.StrongsDef).ToArray(),
                KjvDefs = batch.Select(e => e.KjvDef).ToArray(),
            }, transaction, cancellationToken: token));
        }

        transaction.Commit();

        return inserted;
    }
}
