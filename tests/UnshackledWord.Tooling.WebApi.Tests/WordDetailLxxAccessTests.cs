using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Features.WordDetail;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.WebApi.Elberfelder.GetWordDetail;
using UnshackledWord.Domain.WebApi.Lxx;
using UnshackledWord.Tooling.WebApi.Auth;
using ChapterEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Lxx.GetLxxChapter.Endpoint;
using ElbEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Elberfelder.GetWordDetail.Endpoint;
using EquivalentsEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Elberfelder.GetStrongsEquivalents.Endpoint;
using RevisionEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Revision.GetWordDetail.Endpoint;
using RevisionRequest = UnshackledWord.Tooling.WebApi.Endpoints.Revision.GetWordDetail.Request;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0043.4 to 0043.6: only Admin/Maintainer get the LXX equivalents; for everyone else the data is not even read.</summary>
public class WordDetailLxxAccessTests
{
    private readonly ILxxEquivalentReadRepository _equivalents = Substitute.For<ILxxEquivalentReadRepository>();

    public WordDetailLxxAccessTests()
    {
        _equivalents.GetByStepWordIdsAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(new LxxEquivalentRows([new LxxEquivalentTokenRow { StepWordId = 1, Original = "x", Form = "ἀρχῇ" }], []));
    }

    private static GetWordDetailResponse Detail() => new() { WordId = 2, Readings = [new OriginalReadingResponse { StepWordId = 1, Language = "hebrew" }] };

    private static Action<DefaultHttpContext> As(string? role) => context => context.User = role switch
    {
        null => new ClaimsPrincipal(new ClaimsIdentity()),
        _ => new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "5"), new Claim(ClaimTypes.Role, role)], "test", ClaimTypes.Name, ClaimTypes.Role)),
    };

    [Theory]
    [InlineData(null, false)]
    [InlineData(AppRoles.User, false)]
    [InlineData(AppRoles.Reviewer, false)]
    [InlineData(AppRoles.Maintainer, true)]
    [InlineData(AppRoles.Admin, true)]
    public async Task Only_maintainers_get_lxx_equivalents(string? role, bool visible)
    {
        var words = Substitute.For<IWordDetailService>();
        words.GetAsync(2, Arg.Any<CancellationToken>()).Returns(Detail());
        var revisions = Substitute.For<IRevisionWordDetailService>();
        revisions.GetAsync(2, Arg.Any<CancellationToken>()).Returns(Detail());

        var elb = Factory.Create<ElbEndpoint>(As(role), words, new LxxEquivalentResolver(_equivalents));
        await elb.HandleAsync(new GetWordDetailRequest { WordId = 2 }, TestContext.Current.CancellationToken);
        var revision = Factory.Create<RevisionEndpoint>(As(role), revisions, new LxxEquivalentResolver(_equivalents));
        await revision.HandleAsync(new RevisionRequest { RevisionWordId = 2 }, TestContext.Current.CancellationToken);

        (elb.Response.Readings[0].Lxx is not null).ShouldBe(visible);
        (revision.Response.Readings[0].Lxx is not null).ShouldBe(visible);
        elb.HttpContext.Response.Headers.CacheControl.ToString().ShouldContain("private");
        revision.HttpContext.Response.Headers.CacheControl.ToString().ShouldBe("no-store");
        await _equivalents.Received(visible ? 2 : 0).GetByStepWordIdsAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(AppRoles.User, false)]
    [InlineData(AppRoles.Reviewer, false)]
    [InlineData(AppRoles.Maintainer, true)]
    [InlineData(AppRoles.Admin, true)]
    public async Task Only_maintainers_get_macula_links_in_the_lxx_chapter(string? role, bool visible)
    {
        _equivalents.GetMaculaLinksAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([new LxxMaculaLinkRow { LxxWordId = 7, StepWordId = 1 }]);
        var word = new LxxWordResponse { Id = 7 };
        var chapters = Substitute.For<ILxxChapterReadService>();
        chapters.GetChapterAsync(1, 1, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new GetLxxChapterResponse { Verses = [new LxxElbVerseResponse { Units = [new LxxUnitResponse { Words = [word] }] }] });

        var endpoint = Factory.Create<ChapterEndpoint>(As(role), chapters, new LxxEquivalentResolver(_equivalents));
        await endpoint.ExecuteAsync(new GetLxxChapterRequest { BibleBookId = 1, Chapter = 1 }, TestContext.Current.CancellationToken);

        (word.MaculaHebrewWordIds is not null).ShouldBe(visible);
        endpoint.HttpContext.Response.Headers.CacheControl.ToString().ShouldBe("private, no-cache");
        await _equivalents.Received(visible ? 1 : 0).GetMaculaLinksAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Equivalents_per_number_need_the_role()
    {
        var endpoint = Factory.Create<EquivalentsEndpoint>(new LxxStrongsEquivalentService(_equivalents, Substitute.For<IStrongsLexiconRepository>()));

        endpoint.Definition.AllowedRoles.ShouldBe([AppRoles.Admin, AppRoles.Maintainer]);
        endpoint.Definition.AnonymousVerbs.ShouldBeNull();
        typeof(EquivalentsEndpoint).GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty();
    }
}
