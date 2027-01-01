using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Books;
using Xunit;
using MergeAuthor = UnshackledWord.Tooling.WebApi.Endpoints.Books.Authors.Merge.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.9: merge, preview and the maintainer lists are for Admin and Maintainer; how a merge is answered.</summary>
public class LibraryMergeEndpointTests
{
    private readonly ILibraryRepository _repository = Substitute.For<ILibraryRepository>();

    private static Action<DefaultHttpContext> As(string? role) => context =>
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "5")];
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
    };

    [Fact]
    public void Merge_preview_and_full_lists_need_a_login_and_a_maintainer_role()
    {
        var types = typeof(RouteGroupConfig).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, Name: "Endpoint" } && t.Namespace!.StartsWith(typeof(RouteGroupConfig).Namespace! + ".", StringComparison.Ordinal))
            .Where(t => t.Namespace!.Split('.')[^1] is "Merge" or "MergePreview" or "All")
            .ToList();

        types.Count.ShouldBe(8);
        foreach (var type in types)
        {
            type.IsDefined(typeof(RequiresLoginAttribute), false).ShouldBeTrue();
        }

        var endpoint = Factory.Create<MergeAuthor>(As(AppRoles.Admin), new AuthorService(_repository));
        endpoint.Definition.AllowedRoles.ShouldBe([AppRoles.Admin, AppRoles.Maintainer], ignoreOrder: true);
    }

    [Theory]
    [InlineData(null, 1, 2, LibraryWriteStatus.Ok, 403)]
    [InlineData(AppRoles.Maintainer, 2, 2, LibraryWriteStatus.Ok, 400)]
    [InlineData(AppRoles.Maintainer, 1, 2, LibraryWriteStatus.NotFound, 404)]
    [InlineData(AppRoles.Maintainer, 1, 2, LibraryWriteStatus.BothReading, 409)]
    [InlineData(AppRoles.Admin, 1, 2, LibraryWriteStatus.Ok, 200)]
    public async Task A_merge_gets_its_status(string? role, int id, int intoId, LibraryWriteStatus result, int expected)
    {
        _repository.MergeAuthorsAsync(default, default, default!, default).ReturnsForAnyArgs(
            new LibraryWrite<LibraryAuthor>(result, new LibraryAuthor(2, new AuthorData("Owen", "John", null), 5, 3)));
        var endpoint = Factory.Create<MergeAuthor>(As(role), new AuthorService(_repository));

        await endpoint.HandleAsync(new MergeLibraryEntryRequest { Id = id, IntoId = intoId }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(expected);
    }
}
