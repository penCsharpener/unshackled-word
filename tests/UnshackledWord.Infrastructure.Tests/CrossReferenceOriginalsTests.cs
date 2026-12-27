using System.Data;
using Dapper;
using Npgsql;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.CrossReferences;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Infrastructure.Lxx;
using UnshackledWord.Infrastructure.Repositories;

namespace UnshackledWord.Infrastructure.Tests;

/// <summary>
/// Roadmap 0024.1: the original text of cross reference verses. The pure grouping runs always; the query against the STEP tables needs
/// <c>UNSHACKLEDWORD_TEST_POSTGRES</c> (a copy of the dev database with the STEP import, read only) and is skipped otherwise.
/// </summary>
public class CrossReferenceOriginalsTests
{
    private const string EnvVar = "UNSHACKLEDWORD_TEST_POSTGRES";
    private const int Gen11 = 1001001;
    private const int Joh11 = 43001001;
    private const int Spr822 = 20008022;
    private const int Dan24 = 27002004;

    private static ChapterOriginalWordRow Word(int id, int refId, int position, string text, string? code) =>
        new() { Id = id, HebRefId = refId, Position = position, Original = text, MorphologyCode = code };

    [Fact]
    public void Build_KeepsTheReadingOrder_AndMarksGreek()
    {
        // two STEP verses in one reader verse: the positions begin again
        var result = CrossReferenceOriginals.Build(
            [Word(1, Joh11, 1, "Ἐν", "PREP"), Word(2, Joh11, 2, "ἦν", "V-IAI-3S"), Word(3, Joh11, 1, "ὁ", "T-NSM")], hebrew: false);

        result[Joh11].Language.ShouldBe("greek");
        result[Joh11].Text.ShouldBe("Ἐν ἦν ὁ");
    }

    [Fact]
    public void Build_PutsNoSpaceAfterAMaqaf()
    {
        var result = CrossReferenceOriginals.Build(
            [Word(1, Gen11, 1, "אֶת\u05BE", "HTo"), Word(2, Gen11, 2, "הָעֹלָה", "HTd/Ncfsa"), Word(3, Gen11, 3, "אֵל", "HNcmsa")],
            hebrew: true);

        result[Gen11].Text.ShouldBe("אֶת\u05BEהָעֹלָה אֵל");
    }

    private static ChapterOriginalWordRow Keyed(int id, int refId, int position, string? strongs) =>
        new() { Id = id, HebRefId = refId, Position = position, Original = "x", Strongs = strongs };

    [Theory]
    [InlineData("G3004G", "G3004")]
    [InlineData("H1254A", "H1254")]
    [InlineData("H1254", "H1254")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void BaseNumber_StripsVariantLetters(string? strongs, string? expected)
    {
        CrossReferenceOriginals.BaseNumber(strongs).ShouldBe(expected);
    }

    [Fact]
    public void BuildStrongs_ReturnsDistinctKeysInReadingOrder_AndIgnoresWordsWithoutStrongs()
    {
        var result = CrossReferenceOriginals.BuildStrongs(
            [Keyed(1, Joh11, 1, "G0746"), Keyed(2, Joh11, 2, null), Keyed(3, Joh11, 1, "G2316"), Keyed(4, Joh11, 2, "G0746"), Keyed(5, Spr822, 1, null)],
            new HashSet<string>());

        result[Joh11].ShouldBe(["G0746", "G2316"]);
        result.ContainsKey(Spr822).ShouldBeFalse();
    }

    [Fact]
    public void BuildStrongs_DropsKeysWhoseBaseNumberIsFrequent()
    {
        var result = CrossReferenceOriginals.BuildStrongs(
            [Keyed(1, Joh11, 1, "G2532"), Keyed(2, Joh11, 2, "G3056G"), Keyed(3, Gen11, 1, "H0430A")],
            new HashSet<string> { "G2532", "H0430" });

        result[Joh11].ShouldBe(["G3056G"]);
        result.ContainsKey(Gen11).ShouldBeFalse();
    }

    [Fact]
    public void Build_PicksAramaicByMajorityOfGrammarCodes_AndReturnsOneEntryPerVerse()
    {
        var result = CrossReferenceOriginals.Build(
        [
            Word(1, Dan24, 1, "וַיְדַבְּרוּ", "HVqw3mp"), Word(2, Dan24, 2, "מַלְכָּא", "ANcmsd"), Word(3, Dan24, 3, "חֲלְמָא", "ANcmsd"),
            Word(4, Gen11, 1, "בְּרֵאשִׁ֖ית", "HR/Ncfsa"),
        ], hebrew: true);

        result.Count.ShouldBe(2);
        result[Dan24].Language.ShouldBe("aramaic");
        result[Gen11].Language.ShouldBe("hebrew");
    }

    [Fact]
    public void Build_ReturnsNothingForVersesWithoutWords()
    {
        CrossReferenceOriginals.Build([], hebrew: true).ShouldBeEmpty();
    }

    [Fact]
    public async Task GetOriginalWordsOfVersesAsync_ReturnsHebrewForOldAndGreekForNewTestament_InOneQueryPerTestament() => await WithReaderAsync(async repository =>
    {
        var hebrew = CrossReferenceOriginals.Build(await repository.GetOriginalWordsOfVersesAsync(true, [Gen11, Spr822, Dan24, 1001999]), hebrew: true);
        var greek = CrossReferenceOriginals.Build(await repository.GetOriginalWordsOfVersesAsync(false, [Joh11]), hebrew: false);

        hebrew.Keys.ShouldBe([Gen11, Spr822, Dan24], ignoreOrder: true);
        hebrew[Gen11].Language.ShouldBe("hebrew");
        hebrew[Gen11].Text.ShouldContain("אֱלֹהִ");
        hebrew[Dan24].Language.ShouldBe("aramaic");
        greek.Keys.ShouldBe([Joh11]);
        greek[Joh11].Language.ShouldBe("greek");
        greek[Joh11].Text.ShouldStartWith("Ἐν");
    });

    [Fact]
    public async Task GetOriginalWordsOfVersesAsync_ReturnsOneOriginalPerVerseOfARange() => await WithReaderAsync(async repository =>
    {
        var ids = new[] { 20008022, 20008023, 20008024 };

        var result = CrossReferenceOriginals.Build(await repository.GetOriginalWordsOfVersesAsync(true, ids), hebrew: true);

        result.Keys.OrderBy(k => k).ShouldBe(ids);
        result.Values.ShouldAllBe(o => o.Language == "hebrew" && o.Text.Length > 0);
    });

    [Fact]
    public async Task GetOriginalWordsOfVersesAsync_ReturnsNoWordsForAVerseWithoutOriginals_AndSkipsTheQueryForNoIds() => await WithReaderAsync(async repository =>
    {
        var result = CrossReferenceOriginals.Build(await repository.GetOriginalWordsOfVersesAsync(true, [1001999]), hebrew: true);

        result.ShouldBeEmpty();
        (await repository.GetOriginalWordsOfVersesAsync(false, [])).ShouldBeEmpty();
    });

    [Fact]
    public async Task GetChapterOriginalWordsAsync_TranslatesReaderVersesThroughTheCountingTable_Micah4And5() => await WithReaderAsync(async repository =>
    {
        // Reader (Hebrew) Micha 4,14 is STEP (English) 5:1; reader 5,1 (Bethlehem) is STEP 5:2.
        var chapter4 = await repository.GetChapterOriginalWordsAsync(true, 33, 4, TestContext.Current.CancellationToken);
        var chapter5 = await repository.GetChapterOriginalWordsAsync(true, 33, 5, TestContext.Current.CancellationToken);
        chapter4.Select(w => w.HebRefId % 1000).Distinct().Max().ShouldBe(14);
        chapter4.Where(w => w.HebRefId == 33004014).OrderBy(w => w.Position).First().Original.ShouldStartWith("ע"); // עַתָּה, "Jetzt"
        chapter5.Where(w => w.HebRefId == 33005001).Select(w => w.Original).ShouldContain(o => o.Contains("לֶ֣חֶם"));
        chapter5.Select(w => w.Id).ShouldBeUnique();
    });
    [Fact]
    public async Task GetOriginalWordsOfVersesAsync_TranslatesReaderVersesThroughTheCountingTable() => await WithReaderAsync(async repository =>
    {
        var words = await repository.GetOriginalWordsOfVersesAsync(true, [33004014, 33005001], TestContext.Current.CancellationToken);
        words.Where(w => w.HebRefId == 33004014).ShouldNotBeEmpty();
        words.Where(w => w.HebRefId == 33005001).Select(w => w.Original).ShouldContain(o => o.Contains("לֶ֣חֶם"));
    });
    [Fact]
    public async Task LxxChapterSql_PutsTheUnitsOnTheReaderVerse_Isa9_6IsRahlfs9_5()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var grid = await connection.QueryMultipleAsync(LxxReadSql.Chapter, new { FromHebRefId = 23009001, ToHebRefId = 23009999 });
        await grid.ReadAsync<int>();
        var units = (await grid.ReadAsync()).Select(u => (IDictionary<string, object>)u).ToList();
        // Elb (English counting here): Jes 9,6 "Denn ein Kind ist uns geboren" is Rahlfs 9:5 (Swete 9:6), Jes 9,7 is Rahlfs 9:6.
        units.Where(u => (int)u["HebRefId"] == 23009006).Select(u => (int)u["Verse"]).ShouldBe([5]);
        units.Where(u => (int)u["HebRefId"] == 23009007).Select(u => (int)u["Verse"]).ShouldBe([6]);
    }
    [Fact]
    public async Task ChapterEditionMarks_Mt6_DoxologyIsTrByzOnly_AndVerse9HasNoMark()
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");
        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        var marks = await new GreekEditionRepository(new ConnectionDbReader(connection)).GetChapterEditionMarksAsync(40, 6, TestContext.Current.CancellationToken);
        var words = await new VerseMappingRepository(new ConnectionDbReader(connection), null!).GetChapterOriginalWordsAsync(false, 40, 6, TestContext.Current.CancellationToken);
        var byId = marks.ToDictionary(m => m.StepWordId);
        Assert.SkipWhen(marks.Count == 0, "No edition data imported.");

        var doxology = words.Where(w => w.HebRefId % 1000 == 13 && byId.ContainsKey(w.Id)).ToList();
        doxology.ShouldNotBeEmpty();
        doxology.ShouldAllBe(w => byId[w.Id].MainCodes.SequenceEqual(new[] { "TR", "Byz" }));
        words.Where(w => w.HebRefId % 1000 == 9).ShouldAllBe(w => !byId.ContainsKey(w.Id));
    }

    private static async Task WithReaderAsync(Func<VerseMappingRepository, Task> test)
    {
        var connectionString = Environment.GetEnvironmentVariable(EnvVar);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), $"{EnvVar} is not set.");

        using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        await test(new VerseMappingRepository(new ConnectionDbReader(connection), null!));
    }

    private sealed class ConnectionDbReader(IDbConnection connection) : IDbReader
    {
        public Task<T?> ReadFirstOrDefaultAsync<T>(string sql, object? param = null) => connection.QueryFirstOrDefaultAsync<T>(sql, param);

        public async Task<IEnumerable<T>> ReadAsListAsync<T>(string sql, object? param = null) => await connection.QueryAsync<T>(sql, param);

        public Task<T?> ExecuteScalarAsync<T>(string sql, object? param = null) => connection.ExecuteScalarAsync<T>(sql, param);

        public Task<List<T>> ReadMultipleAsListAsync<T>(string sql, object? param, Func<IMultiDbReader, Task<List<T>>> mappingFunc, CancellationToken token = default) =>
            throw new NotSupportedException();
    }
}
