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
using CreateBook = UnshackledWord.Tooling.WebApi.Endpoints.Books.Create.Endpoint;
using CreateAuthor = UnshackledWord.Tooling.WebApi.Endpoints.Books.Authors.Create.Endpoint;
using DeleteBook = UnshackledWord.Tooling.WebApi.Endpoints.Books.Delete.Endpoint;
using DeletePublisher = UnshackledWord.Tooling.WebApi.Endpoints.Books.Publishers.Delete.Endpoint;
using UpdateBook = UnshackledWord.Tooling.WebApi.Endpoints.Books.Update.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.2: every library endpoint needs a login, and how writes and refusals are answered.</summary>
public class LibraryEndpointTests
{
    private readonly ILibraryRepository _repository = Substitute.For<ILibraryRepository>();

    private static Action<DefaultHttpContext> As(string? role) => context =>
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "5")];
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
    };

    private BookService Books() => new(_repository, Substitute.For<IReadingRepository>(), TimeProvider.System);

    private static UpdateBookRequest Request() => new() { Id = 1, Title = "Holiness", AuthorIds = [1], FirstPage = 1, LastPage = 10 };

    /// <summary>The library is personal to signed-in users: <see cref="RequiresLoginAttribute"/> is the 401 for anonymous callers.</summary>
    [Fact]
    public void Every_library_endpoint_needs_a_login()
    {
        var endpoints = typeof(RouteGroupConfig).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, Name: "Endpoint" } && type.Namespace!.StartsWith(typeof(RouteGroupConfig).Namespace! + ".", StringComparison.Ordinal))
            .ToList();

        endpoints.Count.ShouldBe(35);
        endpoints.ShouldAllBe(e => e.IsDefined(typeof(RequiresLoginAttribute), false));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(AppRoles.Maintainer, true)]
    [InlineData(AppRoles.Admin, true)]
    public void The_caller_comes_from_the_session(string? role, bool maintainer)
    {
        var context = new DefaultHttpContext();
        As(role)(context);

        LibraryHttp.Caller(context.User).ShouldBe(new LibraryCaller(5, maintainer));
    }

    [Theory]
    [InlineData(LibraryWriteStatus.Forbidden, 403)]
    [InlineData(LibraryWriteStatus.NotFound, 404)]
    [InlineData(LibraryWriteStatus.IsbnInUse, 409)]
    [InlineData(LibraryWriteStatus.UnknownAuthor, 400)]
    public async Task A_refused_change_gets_its_status(LibraryWriteStatus refusal, int expected)
    {
        _repository.UpdateBookAsync(default, default!, default!, default).ReturnsForAnyArgs(
            new LibraryWrite<LibraryBook>(refusal, Conflict: new LibraryIsbnConflict("9783161484100", 2, "Other")));
        var endpoint = Factory.Create<UpdateBook>(As(null), Books());

        await endpoint.HandleAsync(Request(), TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_new_book_is_201_and_a_deleted_one_204()
    {
        _repository.CreateBookAsync(default!, default!, default).ReturnsForAnyArgs(call =>
            new LibraryWrite<LibraryBook>(LibraryWriteStatus.Ok, new LibraryBook(1, call.Arg<BookData>(), [], null, 5)));
        _repository.DeleteBookAsync(default, default!, default).ReturnsForAnyArgs(new LibraryWrite<LibraryBook>(LibraryWriteStatus.Ok));
        var create = Factory.Create<CreateBook>(As(null), Books());
        var delete = Factory.Create<DeleteBook>(As(null), Books());

        await create.HandleAsync(Request(), TestContext.Current.CancellationToken);
        await delete.HandleAsync(new BookIdRequest { Id = 1 }, TestContext.Current.CancellationToken);

        create.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status201Created);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status204NoContent);
    }

    [Fact]
    public async Task An_existing_author_and_a_publisher_in_use_are_409()
    {
        _repository.CreateAuthorAsync(default!, default!, default)
            .ReturnsForAnyArgs(new LibraryWrite<LibraryAuthor>(LibraryWriteStatus.NameExists, ExistingId: 4));
        _repository.DeletePublisherAsync(default, default!, default).ReturnsForAnyArgs(new LibraryWrite<LibraryPublisher>(LibraryWriteStatus.InUse));
        var create = Factory.Create<CreateAuthor>(As(null), new AuthorService(_repository));
        var delete = Factory.Create<DeletePublisher>(As(null), new PublisherService(_repository));

        await create.HandleAsync(new SaveAuthorRequest { LastName = "Owen" }, TestContext.Current.CancellationToken);
        await delete.HandleAsync(new LibraryIdRequest { Id = 1 }, TestContext.Current.CancellationToken);

        create.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
    }
}
