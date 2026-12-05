using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Dbo.Composition;
using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0034.2: migration 0063 (generated <c>StrongsKey</c>, composition tables and their CHECKs) and the <see cref="StrongsCompositionRepository"/>
/// reads against a real Postgres with the STEP lexicon (ἐπιβάλλω G1911 = ἐπί G1909 + βάλλω G0906G). One rolled-back transaction per test.
/// Set <c>UNSHACKLEDWORD_TEST_POSTGRES</c>, otherwise the tests are skipped.
/// </summary>
public class StrongsCompositionDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();

        // start from no composition rows for the test keys, whatever the dev DB holds (rolled back with the transaction)
        await connection.ExecuteAsync("""
            DELETE FROM "unshackled-word"."StrongsCompositionLinks" WHERE "ParentKey" IN ('G1911', 'G1872');
            DELETE FROM "unshackled-word"."StrongsCompositionChecks" WHERE "Key" IN ('G1911', 'G1872');
            """, transaction: transaction);

        await test(connection, transaction);

        transaction.Rollback();
    }

    private static Task InsertLinkAsync(IDbConnection c, IDbTransaction t, string parent, string status, short position, string? key, string? form, string kind) =>
        c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "ComponentForm", "Kind", "Source")
            VALUES (@Parent, @Status, @Position, @Key, @Form, @Kind, 'text-parse')
            """, new { Parent = parent, Status = status, Position = position, Key = key, Form = form, Kind = kind }, t);

    private static Task InsertCheckAsync(IDbConnection c, IDbTransaction t, string key, string status, string outcome) =>
        c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source")
            VALUES (@Key, @Status, @Outcome, 'text-parse')
            """, new { Key = key, Status = status, Outcome = outcome }, t);

    /// <summary>Runs the statement in a savepoint and returns the violated constraint, or null when it succeeded.</summary>
    private static async Task<string?> ViolationAsync(IDbConnection c, IDbTransaction t, Func<Task> statement)
    {
        await c.ExecuteAsync("SAVEPOINT probe", transaction: t);
        try
        {
            await statement();
            await c.ExecuteAsync("RELEASE SAVEPOINT probe", transaction: t);
            return null;
        }
        catch (PostgresException ex)
        {
            await c.ExecuteAsync("ROLLBACK TO SAVEPOINT probe", transaction: t);
            return ex.ConstraintName;
        }
    }

    [Fact]
    public Task Generated_key_is_padded_unique_and_keeps_five_digits() => WithTransactionAsync(async (c, t) =>
    {
        var counts = await c.QuerySingleAsync<(long Rows, long Keys)>("""
            SELECT count(*), count(DISTINCT "StrongsKey") FROM "unshackled-word"."StepStrongsLexicon"
            """, transaction: t);
        counts.Keys.ShouldBe(counts.Rows);

        var keys = (await c.QueryAsync<string>("""
            SELECT "StrongsKey" FROM "unshackled-word"."StepStrongsLexicon" WHERE "LanguageId" = 2 AND "Number" IN (906, 1909) AND COALESCE("Extra", '') IN ('', 'G')
            """, transaction: t)).ToList();
        keys.ShouldBe(["G0906G", "G1909"], ignoreOrder: true);

        // lpad must not truncate the five-digit Greek numbers (0034.1)
        (await c.ExecuteScalarAsync<string>("""
            SELECT "StrongsKey" FROM "unshackled-word"."StepStrongsLexicon" WHERE "LanguageId" = 2 AND "Number" = 21422 AND "Extra" IS NULL
            """, transaction: t)).ShouldBe("G21422");

        (await c.ExecuteScalarAsync<bool>("""
            SELECT bool_and("StrongsKey" ~ '^[GH][0-9]{4,5}[A-Za-z]?$') FROM "unshackled-word"."StepStrongsLexicon"
            """, transaction: t)).ShouldBeTrue();

        var duplicate = await ViolationAsync(c, t, () => c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StepStrongsLexicon" ("Id", "LanguageId", "Number", "Extra", "OriginalWord", "OriginalWordNoDiacritics", "Transliteration", "Morphology", "Gloss", "Lexicon")
            SELECT (SELECT max("Id") + 1 FROM "unshackled-word"."StepStrongsLexicon"), 2, 1909, NULL, 'x', 'x', 'x', 'x', 'x', 'x'
            """, transaction: t));
        duplicate.ShouldBe("StepStrongsLexicon_StrongsKey_UQ");
    });

    [Fact]
    public Task Checks_reject_bad_kind_missing_component_self_link_and_malformed_key() => WithTransactionAsync(async (c, t) =>
    {
        (await ViolationAsync(c, t, () => InsertLinkAsync(c, t, "G1911", "confirmed", 1, "G1909", null, "bogus"))).ShouldBe("StrongsCompositionLinks_Kind_CK");
        (await ViolationAsync(c, t, () => InsertLinkAsync(c, t, "G1911", "confirmed", 1, null, null, "prefix"))).ShouldBe("StrongsCompositionLinks_Component_CK");
        (await ViolationAsync(c, t, () => InsertLinkAsync(c, t, "G1911", "confirmed", 1, "G1911", null, "prefix"))).ShouldBe("StrongsCompositionLinks_Self_CK");
        (await ViolationAsync(c, t, () => InsertLinkAsync(c, t, "G191", "confirmed", 1, "G1909", null, "prefix"))).ShouldBe("StrongsCompositionLinks_ParentKey_CK");
        (await ViolationAsync(c, t, () => InsertLinkAsync(c, t, "G1911", "confirmed", 1, "g1909", null, "prefix"))).ShouldBe("StrongsCompositionLinks_ComponentKey_CK");
        (await ViolationAsync(c, t, () => InsertCheckAsync(c, t, "X1911", "confirmed", "links"))).ShouldBe("StrongsCompositionChecks_Key_CK");
        (await ViolationAsync(c, t, () => InsertCheckAsync(c, t, "G1911", "confirmed", "maybe"))).ShouldBe("StrongsCompositionChecks_Outcome_CK");

        // a form without a key is a valid part
        (await ViolationAsync(c, t, () => InsertLinkAsync(c, t, "G1911", "confirmed", 1, null, "ἐπι-", "prefix"))).ShouldBeNull();
    });

    [Fact]
    public Task A_key_holds_a_confirmed_and_a_proposed_check() => WithTransactionAsync(async (c, t) =>
    {
        await InsertCheckAsync(c, t, "G1911", "confirmed", "links");
        await InsertCheckAsync(c, t, "G1911", "proposed", "unknown");
        (await ViolationAsync(c, t, () => InsertCheckAsync(c, t, "G1911", "confirmed", "primitive"))).ShouldBe("StrongsCompositionChecks_PK");

        var entry = await StrongsCompositionRepository.ReadEntryAsync(new TestDbReader(c, t), "G1911");
        entry.Checks.Count.ShouldBe(2);
        entry.State.ShouldBe("links");
    });

    [Fact]
    public Task Confirmed_set_reads_components_with_their_lexicon_entry() => WithTransactionAsync(async (c, t) =>
    {
        await InsertLinkAsync(c, t, "G1911", "confirmed", 2, "G0906G", null, "stem");
        await InsertLinkAsync(c, t, "G1911", "confirmed", 1, "G1909", null, "prefix");
        await InsertLinkAsync(c, t, "G1911", "proposed", 1, "G1872", null, "derivedFrom");
        await InsertCheckAsync(c, t, "G1911", "confirmed", "links");

        var set = await StrongsCompositionRepository.ReadConfirmedAsync(new TestDbReader(c, t), ["G1911"]);

        set.State.ShouldBe("links");
        set.Parts.Select(x => x.ComponentKey).ShouldBe(["G1909", "G0906G"]);
        set.Parts[0].Kind.ShouldBe(StrongsComposition.KindPrefix);
        set.Parts.ShouldAllBe(x => x.Lemma != null && x.Gloss != null);

        var open = await StrongsCompositionRepository.ReadConfirmedAsync(new TestDbReader(c, t), ["G1872"]);
        open.State.ShouldBe(StrongsComposition.Unchecked);
        open.Parts.ShouldBeEmpty();
    });

    /// <summary>Runs the repository's queries on the test's transaction so it sees the fixture rows.</summary>
    private sealed class TestDbReader(IDbConnection connection, IDbTransaction transaction) : IDbReader
    {
        public Task<T?> ReadFirstOrDefaultAsync<T>(string sql, object? param = null) => connection.QueryFirstOrDefaultAsync<T>(sql, param, transaction);

        public async Task<IEnumerable<T>> ReadAsListAsync<T>(string sql, object? param = null) => await connection.QueryAsync<T>(sql, param, transaction);

        public Task<T?> ExecuteScalarAsync<T>(string sql, object? param = null) => connection.ExecuteScalarAsync<T>(sql, param, transaction);

        public Task<List<T>> ReadMultipleAsListAsync<T>(string sql, object? param, Func<IMultiDbReader, Task<List<T>>> mappingFunc, CancellationToken token = default) =>
            throw new NotSupportedException();
    }
}
