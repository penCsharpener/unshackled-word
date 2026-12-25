using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using UnshackledWord.Domain.WebApi.Elberfelder.GetBookText;
using UnshackledWord.TestTooling;
using Endpoint = UnshackledWord.Tooling.WebApi.Endpoints.Elberfelder.GetBookText.Endpoint;
using UnshackledWord.Tooling.WebApi.Endpoints.Elberfelder.GetBookText;

namespace UnshackledWord.Tooling.WebApi.Tests;

public class BookTextTests
{
    private static BookWordRow Word(int hebRefId, string word, bool revised = false, int? basePosition = null) => new()
    {
        HebRefId = hebRefId,
        Chapter = hebRefId / 1000 % 1000,
        Verse = hebRefId % 1000,
        WordInContext = word,
        IsRevised = revised,
        BasePositionInVerse = basePosition,
    };

    [Fact]
    public async Task ReadAsync_RunsTheQueryWithoutRevision_AtLevel0()
    {
        var reader = new FakeDbReader().Returns(Word(19001001, "Glückselig"));

        await BookTextQuery.ReadAsync(reader, 19, 0);

        reader.LastSql.ShouldNotContain("RevisionVerses");
        reader.LastSql.ShouldNotContain("Mapping");
        reader.LastParam("BibleBookId").ShouldBe(19);
    }

    [Fact]
    public async Task ReadAsync_PassesLevelAndBookRangeAsParameters()
    {
        var reader = new FakeDbReader();

        await BookTextQuery.ReadAsync(reader, 19, 150);

        reader.LastSql.ShouldContain("RevisionVerses");
        reader.LastParam("Level").ShouldBe(150);
        reader.LastParam("FromRefId").ShouldBe(19000000);
        reader.LastParam("ToRefId").ShouldBe(19999999);
    }

    [Fact]
    public async Task ReadAsync_GroupsWordsByVerse_WithBasePositionsForRevisedVersesOnly()
    {
        var reader = new FakeDbReader().Returns(
            Word(43003015, "auf"),
            Word(43003015, "daß"),
            Word(43003016, "Denn", revised: true, basePosition: 1),
            Word(43003016, "einzigen", revised: true));

        var verses = await BookTextQuery.ReadAsync(reader, 43, 200);

        verses.Select(v => (v.HebRefId, v.Chapter, v.Verse)).ShouldBe([(43003015, 3, 15), (43003016, 3, 16)]);
        verses[0].Words.ShouldBe(["auf", "daß"]);
        verses[0].BasePositions.ShouldBeNull();
        verses[1].Words.ShouldBe(["Denn", "einzigen"]);
        verses[1].BasePositions.ShouldBe([1, null]);
    }

    private static async Task<Endpoint> CallAsync(string word, string? ifNoneMatch = null)
    {
        var endpoint = Factory.Create<Endpoint>(
            context =>
            {
                context.Response.Body = new MemoryStream();
                context.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();
                if (ifNoneMatch is not null)
                {
                    context.Request.Headers.IfNoneMatch = ifNoneMatch;
                }
            },
            new FakeDbReader().Returns(Word(19001001, word)));

        await endpoint.HandleAsync(new GetBookTextRequest { BibleBookId = 19 }, TestContext.Current.CancellationToken);
        return endpoint;
    }

    [Fact]
    public async Task Get_Answers304WithoutBody_WhileTheTextIsUnchanged()
    {
        var first = (await CallAsync("Glückselig")).HttpContext.Response;
        var etag = first.Headers.ETag.ToString();

        var second = (await CallAsync("Glückselig", etag)).HttpContext.Response;

        etag.ShouldStartWith("W/\"");
        first.Headers.CacheControl.ToString().ShouldBe("public, no-cache");
        first.StatusCode.ShouldBe(StatusCodes.Status200OK);
        second.StatusCode.ShouldBe(StatusCodes.Status304NotModified);
        second.Body.Length.ShouldBe(0);
    }

    [Fact]
    public async Task Get_AnswersTheNewText_AfterAnEdit()
    {
        var etag = (await CallAsync("Glückselig")).HttpContext.Response.Headers.ETag.ToString();

        var response = (await CallAsync("Glücklich", etag)).HttpContext.Response;

        response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        response.Headers.ETag.ToString().ShouldNotBe(etag);
        response.Body.Length.ShouldBeGreaterThan(0);
    }

    [Theory]
    [InlineData(0, 200, false)]
    [InlineData(1, 0, true)]
    [InlineData(66, 1000, true)]
    [InlineData(67, 200, false)]
    [InlineData(19, 1001, false)]
    public void Validator_AllowsBooks1To66_AndLevels0To1000(int book, int level, bool valid) =>
        new GetBookTextValidator().Validate(new GetBookTextRequest { BibleBookId = book, Level = level }).IsValid.ShouldBe(valid);
}
