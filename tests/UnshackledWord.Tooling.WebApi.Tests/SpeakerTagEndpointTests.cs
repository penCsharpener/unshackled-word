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
using ListEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.List.Endpoint;
using PreviewEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.Preview.Endpoint;
using AcceptEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.Accept.Endpoint;
using RejectEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.Reject.Endpoint;
using RejectValidator = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerProposals.Reject.Validator;
using OpenEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerOpen.Endpoint;
using MineEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Speakers.MyProposals.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0041.6/0041.7: roles, validation, dryRun, stale and suggestions of the speaker endpoints.</summary>
public class SpeakerTagEndpointTests
{
    private readonly ISpeakerTagRepository _tags = Substitute.For<ISpeakerTagRepository>();
    private readonly ISpeakerChapterRepository _words = Substitute.For<ISpeakerChapterRepository>();
    private readonly ISpeakerChapterReadService _reader = Substitute.For<ISpeakerChapterReadService>();
    private readonly IVerseMappingRepository _originals = Substitute.For<IVerseMappingRepository>();

    private readonly ISpeakerProposalRepository _suggestions = Substitute.For<ISpeakerProposalRepository>();
    private readonly UnshackledWord.Application.Features.UserAdmin.IAdminLogRepository _adminLog =
        Substitute.For<UnshackledWord.Application.Features.UserAdmin.IAdminLogRepository>();

    private SpeakerProposalService Proposals() => new(_suggestions, _tags, _words, _originals, _reader, _adminLog);

    private static SpeakerProposalRecord Record(string state = "pending") =>
        new(1, 43, 3, new SpeakerWordRef(43003016, 1, 0), new SpeakerWordRef(43003016, 1, 0), false, 7, "hash",
            [new SpeakerProposalWord(43003016, 1, 0, 16, 0, null, new SpeakerValue(7, [], "own"))], 5, DateTimeOffset.UnixEpoch, state, null, null);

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
    public async Task A_user_suggests_with_202_writes_no_tag_and_may_preview()
    {
        var tags = Service();
        _suggestions.ProposeAsync(Arg.Any<SpeakerProposalTarget>(), Arg.Any<IReadOnlyCollection<int>>(),
                Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, SpeakerProposalPlan>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                call.Arg<Func<IReadOnlyList<SpeakerStepValueRow>, SpeakerProposalPlan>>()([new SpeakerStepValueRow { StepWordId = 1, LxxRefId = 43003016, Position = 1, Text = "a" }]);
                return Record();
            });
        _words.GetStepValuesAsync(false, Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([new SpeakerStepValueRow { StepWordId = 1, LxxRefId = 43003016, Position = 1, Text = "a" }]);

        var save = Factory.Create<SaveEndpoint>(As(null), tags, Proposals());
        await save.HandleAsync(Request(), CancellationToken.None);
        var preview = Factory.Create<SaveEndpoint>(As(null), tags, Proposals());
        await preview.HandleAsync(Request(dryRun: true), CancellationToken.None);
        var stale = Factory.Create<SaveEndpoint>(As(null), tags, Proposals());
        await stale.HandleAsync(Request(version: "old"), CancellationToken.None);
        var unchanged = Factory.Create<ResetEndpoint>(As(null), tags, Proposals());
        var reset = Request();
        await unchanged.HandleAsync(new ResetSpeakerTagsRequest { BibleBookId = 43, Chapter = 3, From = reset.From, To = reset.To }, CancellationToken.None);
        var create = Factory.Create<CreateEndpoint>(As(null), _tags);
        await create.HandleAsync(new CreateSpeakerRequest { NameDe = "a", NameEn = "a" }, CancellationToken.None);

        save.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status202Accepted);
        preview.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        stale.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        create.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status403Forbidden);
        await _tags.DidNotReceive().ApplyAsync(Arg.Any<SpeakerTagWrite>(), Arg.Any<IReadOnlyCollection<int>>(),
            Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(SpeakerDecisionStatus.Ok, 200)]
    [InlineData(SpeakerDecisionStatus.NotFound, 404)]
    [InlineData(SpeakerDecisionStatus.NotPending, 400)]
    [InlineData(SpeakerDecisionStatus.Stale, 409)]
    public async Task Accept_and_reject_answer_by_the_decision(SpeakerDecisionStatus decision, int status)
    {
        Service();
        var result = new SpeakerProposalDecision(decision, Record(decision == SpeakerDecisionStatus.Ok ? "accepted" : "rejected"));
        _suggestions.GetAsync(1, Arg.Any<CancellationToken>()).Returns(Record());
        _suggestions.AcceptAsync(1, 5, Arg.Any<IReadOnlyCollection<int>>(),
            Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>(), Arg.Any<CancellationToken>()).Returns(result);
        _suggestions.RejectAsync(1, 5, "no", Arg.Any<CancellationToken>()).Returns(result);

        var accept = Factory.Create<AcceptEndpoint>(As("maintainer"), Proposals());
        await accept.HandleAsync(new AcceptSpeakerProposalRequest { Id = 1 }, CancellationToken.None);
        var reject = Factory.Create<RejectEndpoint>(As("admin"), Proposals());
        await reject.HandleAsync(new RejectSpeakerProposalRequest { Id = 1, Reason = " no " }, CancellationToken.None);

        accept.HttpContext.Response.StatusCode.ShouldBe(status);
        reject.HttpContext.Response.StatusCode.ShouldBe(status);
    }

    [Fact]
    public void The_review_is_for_maintainers_and_a_rejection_needs_a_reason()
    {
        var open = new SpeakerOpenService(Substitute.For<ISpeakerOpenRepository>(), _words);
        BaseEndpoint[] review =
        [
            Factory.Create<ListEndpoint>(Proposals()), Factory.Create<PreviewEndpoint>(Proposals()), Factory.Create<AcceptEndpoint>(Proposals()),
            Factory.Create<RejectEndpoint>(Proposals()), Factory.Create<OpenEndpoint>(open),
        ];
        review.ShouldAllBe(e => e.Definition.AllowedRoles!.Order().SequenceEqual(new[] { "admin", "maintainer" }));
        review.Select(e => e.GetType()).Append(typeof(MineEndpoint))
            .ShouldAllBe(t => t.GetCustomAttributes(true).Any(a => a.GetType().Name == "RequiresLoginAttribute"));

        var validator = new RejectValidator();
        new[] { null, "", "  ", new string('a', 501) }.ShouldAllBe(r => !validator.Validate(new RejectSpeakerProposalRequest { Id = 1, Reason = r }).IsValid);
        validator.Validate(new RejectSpeakerProposalRequest { Id = 1, Reason = "why" }).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("maintainer")]
    public async Task Maintainers_write(string role)
    {
        var endpoint = Factory.Create<SaveEndpoint>(As(role), Service(), Proposals());

        await endpoint.HandleAsync(Request(), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        await _tags.Received(1).ApplyAsync(new SpeakerTagWrite(false, 43, 3, 5, "tags_set"), Arg.Any<IReadOnlyCollection<int>>(),
            Arg.Any<Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_dry_run_only_previews_and_an_old_version_is_a_409()
    {
        var dryRun = Factory.Create<SaveEndpoint>(As("maintainer"), Service(), Proposals());
        await dryRun.HandleAsync(Request(dryRun: true), CancellationToken.None);
        var stale = Factory.Create<SaveEndpoint>(As("maintainer"), Service(), Proposals());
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
