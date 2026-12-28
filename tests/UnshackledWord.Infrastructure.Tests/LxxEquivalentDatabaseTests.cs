using System.Transactions;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.Lxx.Review;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Infrastructure.Lxx;
using UnshackledWord.Infrastructure.Macula;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0043.3 against a database with the MACULA import and the LXX text. Computes the derived columns only, which any run of the step <c>macula</c>
/// does as well. Skipped without <c>UNSHACKLEDWORD_TEST_POSTGRES</c> and while the Greek columns are empty.
/// </summary>
public class LxxEquivalentDatabaseTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";

    private const string TokenRow = """
                                    SELECT m."LxxForm"
                                         , m."LxxStrongs"
                                         , w."Greek"
                                    FROM "unshackled-word"."MaculaHebrewTokens" m
                                             LEFT JOIN "unshackled-word"."LxxWords" w ON w."Id" = m."LxxWordId"
                                    WHERE m."Id" = @Id
                                    """;

    [Fact]
    public async Task Second_run_writes_nothing_and_genesis_1_1_has_its_greek_words()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        var service = new LxxEquivalentService(new LxxEquivalentRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString)),
            NullLogger<LxxEquivalentService>.Instance);

        await service.MatchAllAsync(TestContext.Current.CancellationToken);
        (await service.MatchAllAsync(TestContext.Current.CancellationToken)).ShouldBe(0);

        await using var connection = new NpgsqlConnection(connectionString);
        var reshit = await connection.QuerySingleAsync<(string Form, string Strongs, string Greek)>(TokenRow, new { Id = "o010010010012" });
        // Swete prints the opening of the book in unaccented capitals (ΕΝ ΑΡΧΗ).
        reshit.ShouldBe(("ΑΡΧΗ", "G0746", "ΑΡΧΗ"));
    }

    [Fact]
    public async Task Refresh_with_a_wrong_token_count_throws_and_changes_nothing()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        var repository = new MaculaTokenRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString));
        var token = new MaculaToken("o010010010012", 1, 1, 1, 1, 2, "x", "noun", [], [], Greek: "falsch");

        await Should.ThrowAsync<InvalidOperationException>(() => repository.RefreshLxxSourceAsync([token], TestContext.Current.CancellationToken));

        await using var connection = new NpgsqlConnection(connectionString);
        (await connection.QuerySingleAsync<string>("""
                                                   SELECT m."LxxSourceForm"
                                                   FROM "unshackled-word"."MaculaHebrewTokens" m
                                                   WHERE m."Id" = 'o010010010012'
                                                   """)).ShouldNotBe("falsch");
    }

    /// <summary>Reads only. Both sources (confirmed links or MACULA) give the capitals of Swete's book opening.</summary>
    [Fact]
    public async Task Genesis_1_1_shows_swetes_capitals_with_their_strongs_numbers()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        await using var connection = new NpgsqlConnection(connectionString);
        var id = await connection.QuerySingleAsync<int>("""
                                                        SELECT s."Id"
                                                        FROM "unshackled-word"."StepHebrewWords" s
                                                        WHERE 1=1
                                                          AND s."LxxRefId" = 1001001
                                                          AND s."PositionInVerse" = 1
                                                        """);

        var rows = await new LxxEquivalentReadRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString)).GetByStepWordIdsAsync([id], TestContext.Current.CancellationToken);

        LxxEquivalentResolver.Resolve(rows)[id].Items.Select(i => (i.Greek, i.Strongs)).ShouldBe([("ΕΝ", "G1722"), ("ΑΡΧΗ", "G0746")]);
    }

    /// <summary>Reads only. Gen 1:1 can have confirmed links, so the MACULA case is taken from Psalm 10:1 (Rahlfs 9:22).</summary>
    [Fact]
    public async Task Word_detail_reads_the_equivalents_with_their_rahlfs_reference()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        await using var connection = new NpgsqlConnection(connectionString);
        var ids = (await connection.QueryAsync<int>("""
                                                    SELECT s."Id"
                                                    FROM "unshackled-word"."StepHebrewWords" s
                                                    WHERE s."LxxRefId" = 19010001
                                                    """)).ToList();

        var rows = await new LxxEquivalentReadRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString)).GetByStepWordIdsAsync(ids, TestContext.Current.CancellationToken);
        var items = LxxEquivalentResolver.Resolve(rows).Values.SelectMany(v => v.Items).ToList();

        items.ShouldContain(i => i.Greek == "μακρόθεν" && i.LxxWordId != null);
        items.ShouldContain(i => i.Greek == "ἐν" && i.LxxWordId == null);
        items.ShouldAllBe(i => i.Ref == "Psa.9:22" && i.RefDiffers == true);
    }

    /// <summary>Reads only (0043.5): Genesis 1:1 by either source, both καί without a link, Daniel 3 only in the Old Greek.</summary>
    [Fact]
    public async Task Chapter_links_lead_to_the_hebrew_words()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        var factory = new VerseCountingRepositoryTests.DirectFactory(connectionString);
        var service = new LxxChapterReadService(new LxxReadRepository(factory));
        var resolver = new LxxEquivalentResolver(new LxxEquivalentReadRepository(factory));
        await using var connection = new NpgsqlConnection(connectionString);
        var reshit = await connection.QuerySingleAsync<int>("""
                                                            SELECT s."Id"
                                                            FROM "unshackled-word"."StepHebrewWords" s
                                                            WHERE 1=1
                                                              AND s."LxxRefId" = 1001001
                                                              AND s."PositionInVerse" = 1
                                                            """);

        var genesis = await service.GetChapterAsync(1, 1, false, TestContext.Current.CancellationToken);
        await resolver.AddToAsync(genesis, TestContext.Current.CancellationToken);
        var daniel = await service.GetChapterAsync(27, 3, false, TestContext.Current.CancellationToken);
        await resolver.AddToAsync(daniel, TestContext.Current.CancellationToken);

        var arche = genesis.Verses[0].Units.SelectMany(u => u.Words).Single(w => w.Greek == "ΑΡΧΗ");
        (arche.HebrewWordIds ?? arche.MaculaHebrewWordIds).ShouldBe([reshit]);
        // a verse with several καί: none of them has a certain position
        var kai = genesis.Verses.Select(v => v.Units.SelectMany(u => u.Words).Where(w => w.Greek is "καὶ" or "Καὶ").ToList()).Where(k => k.Count > 1).ToList();
        kai.ShouldNotBeEmpty();
        kai.SelectMany(k => k).ShouldAllBe(w => w.MaculaHebrewWordIds == null);
        var forms = daniel.Verses.SelectMany(v => v.Units).Where(u => u.Words.Any(w => w.MaculaHebrewWordIds != null)).Select(u => u.TextForm).Distinct();
        forms.ShouldBe(["og"]);
    }

    /// <summary>Reads only (0043.6): both directions agree, and a Hebrew number's counts add up to its words.</summary>
    [Fact]
    public async Task Equivalents_per_number_agree_in_both_directions()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        var lexicon = Substitute.For<IStrongsLexiconRepository>();
        lexicon.GetEntriesAsync(Arg.Any<StrongsNumber>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<StrongsNumber>().Number == 4428
            ? [new LexiconEntry { Number = 4428, Extra = "G" }]
            : [new LexiconEntry { Number = call.Arg<StrongsNumber>().Number, Extra = "A" }, new LexiconEntry { Number = call.Arg<StrongsNumber>().Number }]);
        var service = new LxxStrongsEquivalentService(new LxxEquivalentReadRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString)), lexicon);

        var hesed = (await service.GetAsync("H2617", TestContext.Current.CancellationToken))!;
        var eleos = (await service.GetAsync("G1656", TestContext.Current.CancellationToken))!;
        var melech = (await service.GetAsync("H4428", TestContext.Current.CancellationToken))!;

        hesed.Items[0].Strongs.ShouldBe("G1656");
        eleos.Items.Where(i => i.Strongs.StartsWith("H2617", StringComparison.Ordinal)).Sum(i => i.Count).ShouldBe(hesed.Items[0].Count);
        (await service.GetAsync("G3551", TestContext.Current.CancellationToken))!.Items[0].Strongs.ShouldStartWith("H8451");
        await using var connection = new NpgsqlConnection(connectionString);
        var occurrences = await connection.QuerySingleAsync<int>("""
                                                                 SELECT COUNT(*)::int
                                                                 FROM "unshackled-word"."StepHebrewWords" s
                                                                 WHERE split_part(s."RootDisambiguatedStrongsInstance", '_', 1) IN ('H4428', 'H4428G')
                                                                 """);
        (melech.Items.Sum(i => i.Count) + melech.WithoutStrongs + melech.WithoutResult).ShouldBe(occurrences);
        (await service.GetAsync("G1722", TestContext.Current.CancellationToken))!.Items.ShouldBeEmpty();
    }

    /// <summary>Rolled back (0043.7): Ruth 1:1 gets confirmed links, one as MACULA has it, one to another word; only the latter is flagged.</summary>
    [Fact]
    public async Task Review_of_ruth_1_flags_exactly_the_confirmed_link_that_differs()
    {
        var connectionString = await ConnectionStringOrSkipAsync();
        var factory = new VerseCountingRepositoryTests.DirectFactory(connectionString);
        using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);

        var unit = await ReviewUnitAsync();
        var words = unit.Words.Where(w => w.MaculaHebrewWordIds is not null).Take(2).ToList();
        var agreeing = words[0];
        var differing = words[1];
        var other = unit.Hebrew.First(h => !differing.MaculaHebrewWordIds!.Contains(h.Id)).Id;
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            await connection.ExecuteAsync(LxxReviewSql.DeleteLinks, new { Ids = unit.Words.Select(w => w.Id).ToArray() });
            await connection.ExecuteAsync(LxxReviewSql.InsertConfirmedLinks, new
            {
                WordIds = new[] { agreeing.Id, differing.Id }, HebrewIds = new[] { agreeing.MaculaHebrewWordIds![0], other }, UserId = (int?)null,
            });
        }

        var changed = await ReviewUnitAsync();

        changed.Words.Where(w => w.DiffersFromMacula == true).Select(w => w.Id).ShouldBe([differing.Id]);
        changed.Words.Select(w => w.MaculaHebrewWordIds).ShouldBe(unit.Words.Select(w => w.MaculaHebrewWordIds));

        async Task<LxxReviewUnitResponse> ReviewUnitAsync()
        {
            var chapter = await new LxxReviewService(new LxxReviewRepository(factory), new LxxLexiconCache(factory)).GetChapterAsync(8, 1, TestContext.Current.CancellationToken);
            await new LxxEquivalentResolver(new LxxEquivalentReadRepository(factory)).AddToAsync(chapter, TestContext.Current.CancellationToken);
            return chapter.Units.First(u => u.Verse == 1);
        }
    }

    private static async Task<string> ConnectionStringOrSkipAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        var hasInput = await new LxxEquivalentRepository(new VerseCountingRepositoryTests.DirectFactory(connectionString!)).HasInputAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(!hasInput, "MACULA's Greek columns or the LXX text are not imported in this database.");
        return connectionString!;
    }
}
