using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers;
using ListEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.List.Endpoint;
using UpdateEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.Update.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0044.3: which endpoints need a login, who the caller is and how a refusal is answered.</summary>
public class ColorLayerEndpointTests
{
    private readonly IColorLayerRepository _repository = Substitute.For<IColorLayerRepository>();

    private static Action<DefaultHttpContext> As(string? role) => context =>
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "5")];
        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
    };

    [Fact]
    public void Every_endpoint_that_writes_needs_a_login_and_the_three_reads_are_public()
    {
        var endpoints = typeof(RouteGroupConfig).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, Name: "Endpoint" } && type.Namespace!.StartsWith(typeof(RouteGroupConfig).Namespace! + ".", StringComparison.Ordinal))
            .ToList();

        endpoints.Where(e => !e.IsDefined(typeof(RequiresLoginAttribute), false)).Select(e => e.Namespace!.Split('.')[^1]).Order().ShouldBe(["Get", "GetChapter", "List"]);
        endpoints.Count.ShouldBe(18);
    }

    [Theory]
    [InlineData(ColorWriteStatus.Forbidden, 403)]
    [InlineData(ColorWriteStatus.NotFound, 404)]
    [InlineData(ColorWriteStatus.LimitReached, 400)]
    [InlineData(ColorWriteStatus.BadMoveTarget, 400)]
    public async Task A_refused_write_gets_its_status_also_for_a_maintainer(ColorWriteStatus refusal, int expected)
    {
        _repository.UpdateLayerAsync(5, 1, "Neu", null, Arg.Any<CancellationToken>()).Returns(new ColorWriteResult(refusal));
        var endpoint = Factory.Create<UpdateEndpoint>(As(AppRoles.Maintainer), new ColorLayerService(_repository, Substitute.For<IColorBulkTagRepository>()));

        await endpoint.HandleAsync(new UpdateColorLayerRequest { Id = 1, Name = "Neu" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(expected);
    }

    [Theory]
    [InlineData(AppRoles.Admin, true)]
    [InlineData(AppRoles.Maintainer, true)]
    [InlineData(null, false)]
    public async Task Only_admins_and_maintainers_ask_for_hidden_layers_of_others(string? role, bool expected)
    {
        _repository.ListAsync(Arg.Any<ColorLayerViewer>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns([]);
        var endpoint = Factory.Create<ListEndpoint>(As(role), new ColorLayerService(_repository, Substitute.For<IColorBulkTagRepository>()));

        await endpoint.HandleAsync(EmptyRequest.Instance, TestContext.Current.CancellationToken);

        await _repository.Received(1).ListAsync(new ColorLayerViewer(5, expected), null, Arg.Any<CancellationToken>());
    }
}
