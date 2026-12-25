using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts;
using CreateEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Create.Endpoint;
using DeleteEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Delete.Endpoint;
using GetEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.PrintLayouts.Get.Endpoint;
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
        foreach (var type in new[] { typeof(CreateEndpoint), typeof(UpdateEndpoint), typeof(DeleteEndpoint) })
        {
            type.GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty(type.FullName);
        }

        foreach (var type in new[] { typeof(ListEndpoint), typeof(GetEndpoint) })
        {
            type.GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldBeEmpty(type.FullName);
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
}
