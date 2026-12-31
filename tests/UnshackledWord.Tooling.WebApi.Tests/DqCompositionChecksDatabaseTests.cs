using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Tooling.WebApi.Endpoints.DataQuality;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>The word composition checks W1-W4 (roadmap 0034.14) against a real Postgres, in one rolled-back transaction. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.</summary>
public class DqCompositionChecksDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private static readonly DqFacets All = new(null, null);

    private static async Task WithTransactionAsync(Func<IDbConnection, IDbTransaction, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var transaction = connection.BeginTransaction();
        await test(connection, transaction);
        transaction.Rollback();
    }

    private static Task CheckAsync(IDbConnection c, IDbTransaction t, string key, string outcome, string status = "confirmed") =>
        c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source")
            VALUES (@key, @status, @outcome, 'human')
            """, new { key, status, outcome }, t);

    private static Task LinkAsync(IDbConnection c, IDbTransaction t, string parent, string component, string kind = "stem", string status = "confirmed", int position = 1) =>
        c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StrongsCompositionLinks" ("ParentKey", "Status", "Position", "ComponentKey", "Kind", "Source")
            VALUES (@parent, @status, @position, @component, @kind, 'human')
            """, new { parent, status, component, kind, position = (short)position }, t);

    // one after the other: all checks share the connection of the transaction
    private static async Task<Dictionary<string, int>> CountsAsync(IDbConnection c, IDbTransaction t)
    {
        var counts = new Dictionary<string, int>();
        foreach (var code in DqCompositionChecks.Codes)
        {
            counts[code] = (await DqCompositionChecks.CountAsync(c, t, code, All, TestContext.Current.CancellationToken)).Count;
        }

        return counts;
    }

    [Fact]
    public Task Drift_wrong_language_cycle_and_missing_keys_are_listed() => WithTransactionAsync(async (c, t) =>
    {
        var ct = TestContext.Current.CancellationToken;
        var before = await CountsAsync(c, t);

        await CheckAsync(c, t, "G99101", "links");                  // W1: "links" without links
        await LinkAsync(c, t, "G99102", "G99103");                  // W1: links without a check row
        await CheckAsync(c, t, "G99104", "primitive");
        await LinkAsync(c, t, "G99104", "G99103");                  // W1: links although the check says primitive
        await CheckAsync(c, t, "G99105", "links");
        await LinkAsync(c, t, "G99105", "H99106", "derivedFrom");   // W2: Greek word, Hebrew component
        await CheckAsync(c, t, "G99107", "links");
        await CheckAsync(c, t, "G99108", "links");
        await LinkAsync(c, t, "G99107", "G99108");                  // W3: G99107 -> G99108 -> G99107
        await LinkAsync(c, t, "G99108", "G99107");

        var after = await CountsAsync(c, t);
        after["W1"].ShouldBe(before["W1"] + 3);
        after["W2"].ShouldBe(before["W2"] + 1);
        after["W3"].ShouldBe(before["W3"] + 2);
        after["W4"].ShouldBeGreaterThan(before["W4"]);              // none of the test keys is a lexicon entry

        var (_, drift) = await DqCompositionChecks.FindingsAsync(c, t, "W1", All, 1, 5000, ct);
        drift.ShouldContain(f => f.Strongs == "G99101" && f.Detail.Contains("ohne Teile"));
        drift.ShouldContain(f => f.Strongs == "G99102" && f.Detail.Contains("ohne Prüfzeile"));
        drift.ShouldContain(f => f.Strongs == "G99104" && f.Detail.Contains("primitive"));

        var (_, missing) = await DqCompositionChecks.FindingsAsync(c, t, "W4", All, 1, 5000, ct);
        missing.ShouldContain(f => f.Strongs == "G99101" && f.Detail.Contains("fehlt"));
        missing.ShouldContain(f => f.Strongs == "G99103" && f.Detail.Contains("Teil 1 von G99102"));

        var (_, cycle) = await DqCompositionChecks.FindingsAsync(c, t, "W3", All, 1, 5000, ct);
        cycle.Select(f => f.Strongs).ShouldContain("G99107");
        cycle.Select(f => f.Strongs).ShouldContain("G99108");
        DqChecks.IsKnown("W3").ShouldBeTrue();
    });

    [Fact]
    public Task A_proposed_set_is_checked_against_its_own_status_and_a_clean_set_is_not_listed() => WithTransactionAsync(async (c, t) =>
    {
        var before = await CountsAsync(c, t);

        await CheckAsync(c, t, "G99111", "links", "proposed");
        await LinkAsync(c, t, "G99111", "G99112", "stem", "proposed");     // matches: no W1
        await CheckAsync(c, t, "G99111", "links");                         // confirmed check without confirmed links: W1
        await CheckAsync(c, t, "G99113", "primitive");                     // primitive without links: clean
        await LinkAsync(c, t, "G99111", "H99114", "borrowedFrom", "proposed", 2); // borrowedFrom may cross the language: no W2

        var after = await CountsAsync(c, t);
        after["W1"].ShouldBe(before["W1"] + 1);
        after["W2"].ShouldBe(before["W2"]);
        after["W3"].ShouldBe(before["W3"]);
    });
}
