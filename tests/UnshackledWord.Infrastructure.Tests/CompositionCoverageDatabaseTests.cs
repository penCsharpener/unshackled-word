using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.Composition.Coverage;
using UnshackledWord.Infrastructure.Composition;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>The coverage read of roadmap 0034.14 against a real Postgres, in one rolled-back transaction. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c>.</summary>
public class CompositionCoverageDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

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

    [Fact]
    public Task The_states_add_up_to_the_lexicon_size_per_language_and_follow_new_rows() => WithTransactionAsync(async (c, t) =>
    {
        var ct = TestContext.Current.CancellationToken;
        var before = await CompositionCoverageRepository.GetAsync(c, t, ct);
        before.Languages.ShouldAllBe(l => CompositionCoverageBuilder.Adds(l));

        // Two unchecked Greek keys of the lexicon: one gets a confirmed "links", the other only a proposal.
        var keys = (await c.QueryAsync<string>("""
            SELECT l."StrongsKey"
            FROM "unshackled-word"."StepStrongsLexicon" l
            WHERE 1=1
                AND l."LanguageId" = 2
                AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."StrongsCompositionChecks" k WHERE k."Key" = l."StrongsKey")
            ORDER BY l."StrongsKey"
            LIMIT 2
            """, transaction: t)).ToList();
        Assert.SkipWhen(keys.Count < 2, "The lexicon has no two unchecked Greek keys.");

        await c.ExecuteAsync("""
            INSERT INTO "unshackled-word"."StrongsCompositionChecks" ("Key", "Status", "Outcome", "Source")
            VALUES (@first, 'confirmed', 'links', 'human'), (@second, 'proposed', 'links', 'ai')
            """, new { first = keys[0], second = keys[1] }, t);

        var after = await CompositionCoverageRepository.GetAsync(c, t, ct);
        var greekBefore = before.Languages[0];
        var greekAfter = after.Languages[0];

        greekAfter.Lexicon.ShouldBe(greekBefore.Lexicon);
        greekAfter.Links.ShouldBe(greekBefore.Links + 1);
        greekAfter.Proposed.ShouldBe(greekBefore.Proposed + 1);
        greekAfter.Unchecked.ShouldBe(greekBefore.Unchecked - 2);
        greekAfter.OpenProposals.ShouldBe(greekBefore.OpenProposals + 1);
        greekAfter.Sources.Single(s => s.Source == "human").Confirmed.ShouldBe(greekBefore.Sources.Single(s => s.Source == "human").Confirmed + 1);
        greekAfter.Sources.Single(s => s.Source == "ai").Proposed.ShouldBe(greekBefore.Sources.Single(s => s.Source == "ai").Proposed + 1);
        after.Languages.ShouldAllBe(l => CompositionCoverageBuilder.Adds(l));
    });
}
