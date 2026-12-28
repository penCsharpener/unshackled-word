using Dapper;
using Npgsql;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Infrastructure.ColorLayers;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0044.8: the word classes over the whole Bible. Reads only; needs a database with STEP data in <c>UNSHACKLEDWORD_TEST_POSTGRES</c>, otherwise
/// the tests are skipped.
/// </summary>
public class ColorRuleDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    /// <summary>God, Lord, YHWH, Jah, Christ and Jesus. A key without a letter stands for all its letters.</summary>
    private static readonly string[] Titles =
    [
        "H0430", "H0410", "H0433", "H0426", "G2316", "H0136", "H0113", "H4756", "G2962", "H3068", "H3069", "H3050", "G5547", "G2424G",
    ];

    [Fact]
    public async Task No_word_class_hits_God_Lord_YHWH_Jah_Christ_or_Jesus()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var rule = new ColorRuleDefinition([], [], ColorWordClasses.All);

        foreach (var hebrew in new[] { true, false })
        {
            var filter = ColorRuleEvaluator.Filter(hebrew, [rule])!;
            var words = await connection.QueryAsync<ColorSourceWordRow>(hebrew ? ColorRuleSql.HebrewCandidates : ColorRuleSql.GreekCandidates,
                new { filter.StrongsPattern, filter.GrammarPattern });
            var hits = ColorRuleEvaluator.Occurrences(hebrew, rule, [], words).ToList();

            hits.Count.ShouldBeGreaterThan(1000);
            hits.Where(h => ColorRuleMatcher.Roots(h.Word.Strongs).Any(root => Titles.Any(title => ColorRuleMatcher.KeyMatches(title, root))))
                .Select(h => $"{h.Word.HebRefId} {h.Word.Strongs} {h.Word.Grammar}")
                .ShouldBeEmpty();
        }
    }
}
