using System.Security.Claims;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;
using Xunit;
using CreateReading = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Create.Endpoint;
using DeleteReading = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Delete.Endpoint;
using GetBook = UnshackledWord.Tooling.WebApi.Endpoints.Books.Get.Endpoint;
using GetReading = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Get.Endpoint;
using UpdateReading = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Update.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.4: how the reading endpoints answer. The login is covered by <see cref="LibraryEndpointTests"/>.</summary>
public class BookReadingEndpointTests
{
    private readonly IReadingRepository _repository = Substitute.For<IReadingRepository>();

    private static Action<DefaultHttpContext> As(string? role) => context =>
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, "5")];
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
    };

    private ReadingService Readings()
    {
        var timeZones = Substitute.For<IActivityRepository>();
        timeZones.TimeZoneExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);

        return new ReadingService(_repository, timeZones, TimeProvider.System);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static UpdateReadingRequest Change() => new() { Id = 3, FromPage = 1, ToPage = 10, State = "open", TimeZone = "Europe/Berlin" };

    /// <summary>No view for maintainers: the repository is asked for the caller's own reading only.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(AppRoles.Maintainer)]
    [InlineData(AppRoles.Admin)]
    public async Task A_foreign_reading_is_404_for_everybody(string? role)
    {
        _repository.UpdateAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(new ReadingWrite(ReadingWriteStatus.NotFound));
        var get = Factory.Create<GetReading>(As(role), Readings());
        var update = Factory.Create<UpdateReading>(As(role), Readings());
        var delete = Factory.Create<DeleteReading>(As(role), Readings());

        await get.HandleAsync(new GetReadingRequest { Id = 3, TimeZone = "Europe/Berlin" }, Ct);
        await update.HandleAsync(Change(), Ct);
        await delete.HandleAsync(new ReadingIdRequest { Id = 3 }, Ct);

        get.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        update.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status404NotFound);
        await _repository.Received(1).GetAsync(5, 3, Arg.Any<CancellationToken>());
        await _repository.Received(1).DeleteAsync(5, 3, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ReadingWriteStatus.Ok, 201)]
    [InlineData(ReadingWriteStatus.OpenExists, 409)]
    [InlineData(ReadingWriteStatus.UnknownBook, 400)]
    [InlineData(ReadingWriteStatus.OutsideBook, 400)]
    public async Task A_start_gets_its_status(ReadingWriteStatus result, int expected)
    {
        var reading = new StoredReading(3, "open", 1, 10, null, null, DateTimeOffset.UnixEpoch, new ReadingBookResponse(1, "T", null, [], 1, 10), []);
        _repository.CreateAsync(default, default!, default!, default, default)
            .ReturnsForAnyArgs(new ReadingWrite(result, result == ReadingWriteStatus.Ok ? reading : null, 3));
        var endpoint = Factory.Create<CreateReading>(As(null), Readings());

        await endpoint.HandleAsync(new CreateReadingRequest { BookId = 1, TimeZone = "Europe/Berlin" }, Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_closed_range_is_409_and_a_deleted_reading_204()
    {
        _repository.UpdateAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(new ReadingWrite(ReadingWriteStatus.Closed));
        _repository.DeleteAsync(default, default, default).ReturnsForAnyArgs(true);
        var update = Factory.Create<UpdateReading>(As(null), Readings());
        var delete = Factory.Create<DeleteReading>(As(null), Readings());

        await update.HandleAsync(Change(), Ct);
        await delete.HandleAsync(new ReadingIdRequest { Id = 3 }, Ct);

        update.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        delete.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status204NoContent);
    }

    [Fact]
    public async Task A_single_book_carries_the_callers_reading()
    {
        var books = Substitute.For<ILibraryRepository>();
        books.GetBookAsync(1, Arg.Any<CancellationToken>()).Returns(
            new LibraryBook(1, new BookData("T", null, [], null, 1, 10, null, null, null, []), [], null, 9));
        _repository.FindForBookAsync(5, 1, Arg.Any<CancellationToken>()).Returns(new BookReadingReference(3, "finished"));
        var service = new BookService(books, _repository, TimeProvider.System);

        var outcome = await service.GetAsync(new LibraryCaller(5, false), 1, Ct);

        outcome.Response!.Reading.ShouldBe(new BookReadingReference(3, "finished"));
        var endpoint = Factory.Create<GetBook>(As(null), service);
        await endpoint.HandleAsync(new BookIdRequest { Id = 1 }, Ct);
        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }
}
