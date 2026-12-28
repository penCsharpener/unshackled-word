using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers;
using ListEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.List.Endpoint;
using HiddenEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.ColorLayers.SetHidden.Endpoint;
using SeedEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.ColorLayers.SetSeed.Endpoint;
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
    public void Every_endpoint_that_writes_needs_a_login_and_the_four_reads_are_public()
    {
        var endpoints = typeof(RouteGroupConfig).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, Name: "Endpoint" } && type.Namespace!.StartsWith(typeof(RouteGroupConfig).Namespace! + ".", StringComparison.Ordinal))
            .ToList();

        endpoints.Where(e => !e.IsDefined(typeof(RequiresLoginAttribute), false)).Select(e => e.Namespace!.Split('.')[^1]).Order().ShouldBe(["Get", "GetChapter", "List", "ListSpans"]);
        endpoints.Count.ShouldBe(19);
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

    [Fact]
    public async Task Only_admins_and_maintainers_pick_and_hide_and_only_they_read_the_choice()
    {
        var service = new ColorLayerService(_repository, Substitute.For<IColorBulkTagRepository>());
        _repository.ListAsync(Arg.Any<ColorLayerViewer>(), 1, Arg.Any<CancellationToken>()).Returns([new ColorLayerRecord { Id = 1, InSeed = true }]);
        _repository.ListStylesAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>()).Returns([]);
        _repository.SetInSeedAsync(1, true, Arg.Any<CancellationToken>()).Returns(ColorWriteResult.Ok(1));
        _repository.SetHiddenAsync(5, 2, true, "Grund", Arg.Any<CancellationToken>()).Returns(new ColorWriteResult(ColorWriteStatus.NotFound));
        var seed = Factory.Create<SeedEndpoint>(As(AppRoles.Maintainer), service);
        var hidden = Factory.Create<HiddenEndpoint>(As(AppRoles.Maintainer), service);

        await seed.HandleAsync(new SetColorLayerSeedRequest { Id = 1, InSeed = true }, TestContext.Current.CancellationToken);
        await hidden.HandleAsync(new SetColorLayerHiddenRequest { Id = 2, Hidden = true, Reason = " Grund " }, TestContext.Current.CancellationToken);

        foreach (var endpoint in new BaseEndpoint[] { seed, hidden })
        {
            endpoint.GetType().IsDefined(typeof(RequiresLoginAttribute), false).ShouldBeTrue();
            endpoint.Definition.AllowedRoles!.Order().ShouldBe(new[] { AppRoles.Admin, AppRoles.Maintainer }.Order());
        }

        seed.Response.InSeed.ShouldBe(true);
        hidden.HttpContext.Response.StatusCode.ShouldBe(404);
        (await service.GetAsync(new ColorLayerViewer(6, false), 1, TestContext.Current.CancellationToken))!.InSeed.ShouldBeNull();
    }
}
