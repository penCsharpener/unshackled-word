using System.Security.Claims;
using System.Text;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using UnshackledWord.Tooling.WebApi.Extensions;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;
using CreateEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Create.Endpoint;
using DeleteEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Delete.Endpoint;
using ColumnsEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Columns.Endpoint;
using GetEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Get.Endpoint;
using MineEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Proposals.Mine.Endpoint;
using ReviewListEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.List.Endpoint;
using AcceptEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.Accept.Endpoint;
using RejectEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.Reject.Endpoint;
using AcceptEditionEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.AcceptEdition.Endpoint;
using RejectEditionEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutProposals.RejectEdition.Endpoint;
using ClearPageEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Pages.Clear.Endpoint;
using GetPageEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Pages.Get.Endpoint;
using SavePageEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Pages.Save.Endpoint;
using ListEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.List.Endpoint;
using UpdateEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Update.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0040.8: access and status codes of the printed edition endpoints.</summary>
public class PrintLayoutEndpointTests
{
    private readonly IPrintLayoutRepository _repository = Substitute.For<IPrintLayoutRepository>();

    private static ClaimsPrincipal User(int id, params string[] roles) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, id.ToString()), .. roles.Select(r => new Claim(ClaimTypes.Role, r))], "test", ClaimTypes.Name, ClaimTypes.Role));

    private static SavePrintLayoutRequest Request(string isbn) => new()
    {
        Name = "A", FirstPage = 1, LastPage = 2, ColumnsPerPage = 1, LinesPerColumn = 40, ColumnWidthEm = 20m, Isbns = [isbn],
    };

    [Fact]
    public void Writes_ShouldRequireLogin_AndReadsNot()
    {
        foreach (var type in new[] { typeof(CreateEndpoint), typeof(UpdateEndpoint), typeof(DeleteEndpoint), typeof(SavePageEndpoint), typeof(ClearPageEndpoint) })
        {
            type.GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty(type.FullName);
        }

        foreach (var type in new[] { typeof(ListEndpoint), typeof(GetEndpoint), typeof(ColumnsEndpoint), typeof(GetPageEndpoint) })
        {
            type.GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldBeEmpty(type.FullName);
        }
    }

    [Fact]
    public void Suggestions_OwnListNeedsALogin_AndReviewAMaintainerRole()
    {
        typeof(MineEndpoint).GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty();
        var service = new PrintProposalService(_repository, Substitute.For<IPrintBibleTextReader>(), new PrintLayoutColumnsCache(TimeProvider.System));
        BaseEndpoint[] review =
        [
            Factory.Create<ReviewListEndpoint>(service),
            Factory.Create<AcceptEndpoint>(service),
            Factory.Create<RejectEndpoint>(service),
            Factory.Create<AcceptEditionEndpoint>(service),
            Factory.Create<RejectEditionEndpoint>(service),
        ];

        foreach (var endpoint in review)
        {
            endpoint.GetType().GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty(endpoint.GetType().FullName);
            endpoint.Definition.AllowedRoles.ShouldBe([AppRoles.Admin, AppRoles.Maintainer], endpoint.GetType().FullName);
        }
    }

    [Fact]
    public void Caller_ShouldComeFromTheSession()
    {
        PrintLayoutHttp.Caller(new ClaimsPrincipal(new ClaimsIdentity())).ShouldBe(new PrintLayoutCaller(null, false));
        PrintLayoutHttp.Caller(User(7)).ShouldBe(new PrintLayoutCaller(7, false));
        PrintLayoutHttp.Caller(User(7, AppRoles.Maintainer)).ShouldBe(new PrintLayoutCaller(7, true));
        PrintLayoutHttp.Caller(User(7, AppRoles.Admin)).ShouldBe(new PrintLayoutCaller(7, true));
    }

    [Theory]
    [InlineData("9783161484101", StatusCodes.Status400BadRequest)]
    [InlineData("9783161484100", StatusCodes.Status409Conflict)]
    public async Task Create_Refused_ShouldAnswerItsStatus(string isbn, int status)
    {
        var other = new PrintLayout(3, new PrintLayoutData("Other", 1, 2, 1, 40, 20m, false, "continuous", true, false, [isbn], "active"), 1, 0, default);
        _repository.CreateAsync(default!, default!, default)
            .ReturnsForAnyArgs(new PrintLayoutWrite(PrintLayoutWriteStatus.IsbnInUse, Conflict: new PrintLayoutIsbnConflict(isbn, other)));
        var endpoint = Factory.Create<CreateEndpoint>(ctx => ctx.User = User(1, AppRoles.Maintainer), new PrintLayoutService(_repository));

        await endpoint.HandleAsync(Request(isbn), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(status);
    }

    [Fact]
    public async Task Create_ShouldAnswer201()
    {
        _repository.CreateAsync(default!, default!, default)
            .ReturnsForAnyArgs(call => new PrintLayoutWrite(PrintLayoutWriteStatus.Ok, new PrintLayout(3, call.Arg<PrintLayoutData>(), 1, 0, default)));
        var endpoint = Factory.Create<CreateEndpoint>(ctx => ctx.User = User(1, AppRoles.Maintainer), new PrintLayoutService(_repository));

        await endpoint.HandleAsync(Request("9783161484100"), CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status201Created);
    }

    [Theory]
    [InlineData(false, StatusCodes.Status202Accepted)]
    [InlineData(true, StatusCodes.Status409Conflict)]
    public async Task SavePage_Refused_ShouldAnswerItsStatus(bool maintainer, int status)
    {
        _repository.GetAsync(3, Arg.Any<CancellationToken>()).Returns(new PrintLayout(3,
            new PrintLayoutData("A", 1, 2, 1, 40, 20m, false, "continuous", true, false, [], "active"), 7, 0, default));
        _repository.ApplyPageAsync(default, default, default!, default, default!, default)
            .ReturnsForAnyArgs(new PrintPageWrite(new PrintPagePlan(PrintLayoutStatus.Conflict, new PrintLayoutProblem { Code = "stale" })));
        _repository.ProposePageAsync(default, default, default, default!, default!, default).ReturnsForAnyArgs(new PrintProposalWrite(
            Proposal: new PrintPageProposal(5, 3, 2, new PrintProposedPage(new PrintPageContent(), null), null, 1, default, "pending", null, null,
                "A", "active", "U")));
        var reader = Substitute.For<IPrintBibleTextReader>();
        reader.ReadAsync(default).ReturnsForAnyArgs([new PrintTextWord(1001001, 1, "Im")]);
        var service = new PrintPageService(_repository, reader, new PrintLayoutColumnsCache(TimeProvider.System));
        var endpoint = Factory.Create<SavePageEndpoint>(
            ctx => ctx.User = maintainer ? User(1, AppRoles.Maintainer) : User(1), service);

        await endpoint.HandleAsync(new SavePrintPageRequest { Id = 3, Page = 2 }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(status);
    }

    private async Task<ColumnsEndpoint> ColumnsAsync(int id, string state = "active", string? ifNoneMatch = null)
    {
        _repository.GetAsync(3, Arg.Any<CancellationToken>()).Returns(new PrintLayout(3,
            new PrintLayoutData("A", 1, 2, 1, 40, 20m, false, "continuous", true, false, [], state), 7, 0, default));
        _repository.GetColumnsAsync(default, default).ReturnsForAnyArgs([]);
        var reader = Substitute.For<IPrintBibleTextReader>();
        reader.ReadAsync(default).ReturnsForAnyArgs([new PrintTextWord(1001001, 1, "Im"), new PrintTextWord(1001001, 2, "Anfang")]);
        var service = new PrintLayoutColumnsService(_repository, reader, new PrintLayoutColumnsCache(TimeProvider.System));
        var endpoint = Factory.Create<ColumnsEndpoint>(
            context =>
            {
                context.Response.Body = new MemoryStream();
                context.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();
                if (ifNoneMatch is not null) context.Request.Headers.IfNoneMatch = ifNoneMatch;
            },
            service);

        await endpoint.HandleAsync(new PrintLayoutIdRequest { Id = id }, CancellationToken.None);

        return endpoint;
    }

    private static string Body(ColumnsEndpoint endpoint) => Encoding.UTF8.GetString(((MemoryStream)endpoint.HttpContext.Response.Body).ToArray());

    [Fact]
    public async Task Columns_ShouldAnswerEveryColumn_WithAnETag_AndThen304()
    {
        var first = await ColumnsAsync(3);
        var response = first.HttpContext.Response;
        var etag = response.Headers.ETag.ToString();

        response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        response.Headers.CacheControl.ToString().ShouldBe("public, no-cache");
        etag.ShouldStartWith("W/\"");
        Body(first).ShouldContain("\"page\":2,\"column\":1,\"hebRefId\":1001001,\"position\":2,\"estimated\":true", Case.Insensitive);

        var second = await ColumnsAsync(3, ifNoneMatch: etag);

        second.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status304NotModified);
        Body(second).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(3, "proposed")]
    [InlineData(4, "active")]
    public async Task Columns_OfAnEditionTheCallerCannotSee_ShouldAnswer404(int id, string state)
    {
        var endpoint = await ColumnsAsync(id, state);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        endpoint.HttpContext.Response.Headers.CacheControl.ToString().ShouldBe("private, no-store");
    }

    [Theory]
    [InlineData("/api/printLayouts/3/columns", true)]
    [InlineData("/api/elberfelder/bookText/19", true)]
    [InlineData("/api/originalText/19", true)]
    [InlineData("/api/printLayouts/3", false)]
    [InlineData("/api/auth/me/columns", false)]
    public void Compression_ShouldCoverTheLargeBookViewReadsOnly(string path, bool compressed) =>
        BookTextCompressionExtensions.IsCompressed(path).ShouldBe(compressed);
}
