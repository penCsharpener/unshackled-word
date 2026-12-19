using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Application.Features.GrammarForms.FormFill;
using UnshackledWord.Domain.Models.Grammar;
using UnshackledWord.Domain.WebApi.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using GetLemmaEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.GrammarForms.GetLemma.Endpoint;
using ListReviewEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ListAdditionReview.Endpoint;
using ReviewEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.ReviewAddition.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>
/// Roadmap 0037.10: a proposed added form (λύομεν for λύω) is in the lemma read of Admin/Maintainer only (<c>private, no-store</c>), never in the anonymous answer
/// (<c>public, max-age=300</c>); the review endpoint answers 409 for an attested proposal.
/// </summary>
public class GrammarFormAdditionReviewEndpointTests
{
    private static readonly LemmaGroupInfo Luo =
        new(7, "grc", "G3089 λύω", "G3089", "λύω", "λυω", "luō", "to loose", null, MorphologyKey.Verb, ["G3089"], 42, 0, 0, 0);

    private static readonly LemmaFormInfo Luei =
        new(ParadigmGroup.Finite, "V-PAI-3S", "G3089", LemmaFormCorpus.Nt, LemmaFormStatus.Confirmed, MorphologyKey.Present, MorphologyKey.Active, MorphologyKey.Indicative,
            MorphologyKey.Third, MorphologyKey.Singular, null, null, null, null, null, null, null, "λύει", "λύει", ["λύει"], 3);

    private static GrammarFormAddition Proposal(int id, string code, string form) =>
        new(id, Luo.LemmaKey, "G3089", code, "", form, form, "", null, default, default, GrammarFormAdditionStatus.Proposed, GrammarFormAdditionOrigin.Ai);

    private readonly ILemmaFormsReadRepository _reads = Substitute.For<ILemmaFormsReadRepository>();
    private readonly IGrammarFormAdditionRepository _additions = Substitute.For<IGrammarFormAdditionRepository>();

    public GrammarFormAdditionReviewEndpointTests()
    {
        _reads.FindGroupAsync(Luo.LemmaKey, Arg.Any<CancellationToken>()).Returns(Luo);
        _reads.GetFormsAsync(Luo.Id, Arg.Any<CancellationToken>()).Returns([Luei]);
        _reads.GetGlossesAsync(Luo.LemmaKey, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns([]);
        _additions.ListAsync(Luo.LemmaKey, Arg.Any<CancellationToken>()).Returns([Proposal(1, "V-PAI-1P", "λύομεν")]);
    }

    private static ClaimsPrincipal User(string? role) => role is null
        ? new ClaimsPrincipal(new ClaimsIdentity())
        : new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, role)], "test"));

    private async Task<(GetGrammarLemmaResponse Response, HttpContext Http)> ReadAsync(string? role)
    {
        var endpoint = Factory.Create<GetLemmaEndpoint>(ctx => ctx.User = User(role), _reads, _additions);
        await endpoint.HandleAsync(new GetGrammarLemmaRequest { LemmaKey = Luo.LemmaKey }, CancellationToken.None);

        return (endpoint.Response, endpoint.HttpContext);
    }

    private static List<GrammarCellFormResponse> CellForms(GetGrammarLemmaResponse response) =>
        [.. response.Sections.SelectMany(s => s.Tables).SelectMany(t => t.Rows).SelectMany(r => r.Cells).SelectMany(c => c.Forms)];

    [Theory]
    [InlineData(null)]
    [InlineData("Reader")]
    public async Task Anonymous_And_Readers_NeverSeeAProposedAddition(string? role)
    {
        var (response, http) = await ReadAsync(role);

        http.Response.Headers.CacheControl.ToString().ShouldBe("public, max-age=300");
        CellForms(response).Select(f => f.Form).ShouldBe(["λύει"]);
        await _additions.DidNotReceiveWithAnyArgs().ListAsync(default, default);
    }

    [Theory]
    [InlineData(AppRoles.Maintainer)]
    [InlineData(AppRoles.Admin)]
    public async Task Maintainers_SeeTheProposal_Privately(string role)
    {
        var (response, http) = await ReadAsync(role);

        http.Response.Headers.CacheControl.ToString().ShouldBe("private, no-store");
        var proposed = CellForms(response).Single(f => f.Form == "λύομεν");
        (proposed.Code, proposed.Corpus, proposed.Status, proposed.Occurrences).ShouldBe(("V-PAI-1P", LemmaFormCorpus.Added, LemmaFormStatus.Proposed, 0));
        response.ParadigmGroups.SelectMany(p => p.Rows).ShouldContain(r => r.Form == "λύομεν" && r.Status == LemmaFormStatus.Proposed);
    }

    [Fact]
    public async Task Review_OfAnAttestedProposal_Answers409_AndUnknownAction400()
    {
        var attested = Proposal(5, "V-PAI-3S", "λύει");
        _additions.GetAsync(5, Arg.Any<CancellationToken>()).Returns(attested);
        _additions.CountAttestedAsync(Luo.Id, "V-PAI-3S", "", "λύει", Arg.Any<CancellationToken>()).Returns(3);
        var service = new GrammarFormAdditionService(_additions, _reads);

        var confirm = Factory.Create<ReviewEndpoint>(ctx => ctx.User = User(AppRoles.Maintainer), service, _reads, _additions);
        await confirm.HandleAsync(new ReviewGrammarFormAdditionRequest { Id = 5, Action = "confirm" }, CancellationToken.None);
        confirm.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);

        var unknown = Factory.Create<ReviewEndpoint>(ctx => ctx.User = User(AppRoles.Maintainer), service, _reads, _additions);
        await unknown.HandleAsync(new ReviewGrammarFormAdditionRequest { Id = 5, Action = "approve" }, CancellationToken.None);
        unknown.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);

        await _additions.DidNotReceiveWithAnyArgs().SetStatusAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task ReviewList_TableFilter_KeepsTheRowsOfMatchingTables_WithTheirAttestedNeighbours()
    {
        static GrammarFormAdditionReviewRow Row(int id, string code, string form) =>
            new() { Addition = new GrammarFormAdditionResponse { Id = id, LemmaKey = Luo.LemmaKey, Code = code, Form = form } };

        var list = new GrammarFormAdditionReviewListResponse
        {
            Total = 3,
            Rows = [Row(1, "V-PAI-1P", "λύομεν"), Row(2, "V-PAP-NSM", "λύων"), Row(3, "N-NSM", "λύος")],
        };

        await ListReviewEndpoint.EnrichAsync(list.Rows, _reads, CancellationToken.None);
        list.Rows[0].Table.ShouldStartWith("finite.indicative");
        list.Rows[0].Neighbours.Select(n => n.Form).ShouldBe(["λύει"]);
        list.Rows[2].Table.ShouldBeEmpty();

        FormFillTableFilter.TryParse("finite.indicative.*", out var filter, out _).ShouldBeTrue();
        ListReviewEndpoint.ApplyTableFilter(list, filter, page: 1);

        list.Rows.Select(r => r.Addition.Id).ShouldBe([1]);
        list.Total.ShouldBe(1);
        await _reads.Received(1).FindGroupAsync(Luo.LemmaKey, Arg.Any<CancellationToken>());
    }
}
