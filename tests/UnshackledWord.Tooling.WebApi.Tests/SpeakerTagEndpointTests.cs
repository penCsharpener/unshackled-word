using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;
using UnshackledWord.Domain.WebApi.Speakers;
using UnshackledWord.Tooling.WebApi.Endpoints.Speakers;
using CreateEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Speakers.CreateSpeaker.Endpoint;
using ResetEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Speakers.ResetSpeakerTags.Endpoint;
using SaveEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Speakers.SaveSpeakerTags.Endpoint;
using SaveValidator = UnshackledWord.Tooling.WebApi.Endpoints.Speakers.SaveSpeakerTags.Validator;
using SearchEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Speakers.SearchSpeakers.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0041.6: roles, validation, dryRun and stale of the speaker write endpoints.</summary>
public class SpeakerTagEndpointTests
{
    private readonly ISpeakerTagRepository _tags = Substitute.For<ISpeakerTagRepository>();
    private readonly ISpeakerChapterRepository _words = Substitute.For<ISpeakerChapterRepository>();
    private readonly ISpeakerChapterReadService _reader = Substitute.For<ISpeakerChapterReadService>();
    private readonly IVerseMappingRepository _originals = Substitute.For<IVerseMappingRepository>();

    private SpeakerTagService Service()
    {
        _originals.GetChapterOriginalWordsAsync(false, 43, 3, Arg.Any<CancellationToken>())
            .Returns([new ChapterOriginalWordRow { Id = 1, HebRefId = 43003016, Position = 1 }]);
        _words.GetStepValuesAsync(false, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([new SpeakerStepValueRow { StepWordId = 1, LxxRefId = 43003016, Position = 1, Text = "a" }]);
        _tags.SpeakerExistsAsync(7, Arg.Any<CancellationToken>()).Returns(true);
        _reader.GetChapterAsync(43, 3, 200, Arg.Any<IReadOnlyDictionary<int, SpeakerTagValue?>?>(), Arg.Any<CancellationToken>())
            .Returns(new GetSpeakerChapterResponse());
        return new SpeakerTagService(_tags, _words, _originals, _reader);
    }

    private static Action<DefaultHttpContext> As(string? role) => context =>
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "5")];
        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
    };

    private static SaveSpeakerTagsRequest Request(bool dryRun = false, string? version = null) => new()
    {
        BibleBookId = 43, Chapter = 3, From = new SpeakerWordAddress { Verse = 16, Position = 1 }, To = new SpeakerWordAddress { Verse = 16, Position = 1 },
        SpeakerId = 7, DryRun = dryRun, TagVersion = version,
    };

    [Fact]
    public async Task Users_without_a_maintainer_role_get_403_and_nothing_is_written()
    {
        var save = Factory.Create<SaveEndpoint>(As(null), Service());
        await save.HandleAsync(Request(dryRun: true), CancellationToken.None);
        var reset = Factory.Create<ResetEndpoint>(As(null), Service());
        await reset.HandleAsync(new ResetSpeakerTagsRequest(), CancellationToken.None);
        var create = Factory.Create<CreateEndpoint>(As(null), _tags);
        await create.HandleAsync(new CreateSpeakerRequest { NameDe = "a", NameEn = "a" }, CancellationToken.None);

        new[] { save.HttpContext, reset.HttpContext, create.HttpContext }.ShouldAllBe(c => c.Response.StatusCode == StatusCodes.Status403Forbidden);
        _tags.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("maintainer")]
    public async Task Maintainers_write(string role)
    {
        var endpoint = Factory.Create<SaveEndpoint>(As(role), Service());

        await endpoint.HandleAsync(Request(), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        await _tags.Received(1).ApplyAsync(new SpeakerTagWrite(false, 43, 3, 5, "tags_set"), Arg.Any<IReadOnlyCollection<int>>(),
            Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_dry_run_only_previews_and_an_old_version_is_a_409()
    {
        var dryRun = Factory.Create<SaveEndpoint>(As("maintainer"), Service());
        await dryRun.HandleAsync(Request(dryRun: true), CancellationToken.None);
        var stale = Factory.Create<SaveEndpoint>(As("maintainer"), Service());
        await stale.HandleAsync(Request(dryRun: true, version: "old"), CancellationToken.None);

        dryRun.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        stale.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        await _tags.DidNotReceive().ApplyAsync(Arg.Any<SpeakerTagWrite>(), Arg.Any<IReadOnlyCollection<int>>(),
            Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_request_needs_a_chapter_both_ends_and_exactly_one_speaker_choice()
    {
        var validator = new SaveValidator();
        validator.Validate(Request()).IsValid.ShouldBeTrue();

        var both = Request();
        both.Narrator = true;
        var neither = Request();
        neither.SpeakerId = null;
        var open = Request();
        open.To = null;
        var chapter = Request();
        chapter.Chapter = 99;
        var book = Request();
        book.BibleBookId = 67;

        new[] { both, neither, open, chapter, book }.ShouldAllBe(r => !validator.Validate(r).IsValid);
    }

    [Fact]
    public void Every_write_and_the_search_require_login()
    {
        foreach (var type in new[] { typeof(SaveEndpoint), typeof(ResetEndpoint), typeof(CreateEndpoint), typeof(SearchEndpoint) })
        {
            type.GetCustomAttributes(inherit: true).Select(a => a.GetType().Name).ShouldContain("RequiresLoginAttribute");
        }
    }
}
