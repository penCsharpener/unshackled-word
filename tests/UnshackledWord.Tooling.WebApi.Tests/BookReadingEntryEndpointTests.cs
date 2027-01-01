using System.Security.Claims;
using System.Text.Json;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;
using Xunit;
using CreateEntry = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Entries.Create.Endpoint;
using DeleteEntry = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Entries.Delete.Endpoint;
using GetReading = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Get.Endpoint;
using ListReadings = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.List.Endpoint;
using UpdateEntry = UnshackledWord.Tooling.WebApi.Endpoints.Books.Readings.Entries.Update.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0047.5 and 0047.6: the entry endpoints and the numbers in the responses, with the worked example of 05.</summary>
public class BookReadingEntryEndpointTests
{
    private const string Zone = "Europe/Berlin";

    /// <summary>A Thursday.</summary>
    private static readonly DateOnly Today = new(2027, 1, 7);

    private readonly IReadingRepository _repository = Substitute.For<IReadingRepository>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void AsUser(DefaultHttpContext context) => context.User =
        new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "5")], "test"));

    private ReadingService Readings()
    {
        var timeZones = Substitute.For<IActivityRepository>();
        timeZones.TimeZoneExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _repository.TodayAsync(Zone, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(Today);

        return new ReadingService(_repository, timeZones, TimeProvider.System);
    }

    private static StoredReading Example() => new(3, "open", 1, 300, Today.AddDays(9), null, DateTimeOffset.UnixEpoch,
        new ReadingBookResponse(1, "T", null, [], 1, 300),
        [new StoredEntry(11, Today.AddDays(-3), 1, 20), new StoredEntry(12, Today.AddDays(-1), 21, 50), new StoredEntry(13, Today, 41, 60)]);

    private static ReadingEntryRequest Entry() => new() { Id = 3, EntryId = 13, FromPage = 41, ToPage = 60, ReadOn = Today, TimeZone = Zone };

    private static void ShouldBeTheExample(ReadingNumbersResponse numbers)
    {
        (numbers.PagesTotal, numbers.PagesRead, numbers.PagesRemaining, numbers.ReadingDays, numbers.NoForecast).ShouldBe((300, 60, 240, 3, null));
        numbers.PerCalendarDay.ShouldBe(new ReadingSpeedResponse(15, new DateOnly(2027, 1, 23)));
        numbers.PerReadingDay.ShouldBe(new ReadingSpeedResponse(20, new DateOnly(2027, 1, 19)));
        numbers.Due.ShouldBe(new ReadingDueResponse(new DateOnly(2027, 1, 16), 25, 10, 0));
    }

    [Fact]
    public async Task The_worked_example_comes_out_of_the_endpoint()
    {
        _repository.GetAsync(5, 3, Arg.Any<CancellationToken>()).Returns(Example());
        var endpoint = Factory.Create<GetReading>(AsUser, Readings());

        await endpoint.HandleAsync(new GetReadingRequest { Id = 3, TimeZone = Zone }, Ct);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        var reading = (ReadingResponse)endpoint.Response;
        ShouldBeTheExample(reading.Numbers);
        reading.NextPage.ShouldBe(61);
        reading.Entries!.Select(e => (e.Id, e.NewPages, e.Before)).ShouldBe([(13, 10, null), (12, 30, null), (11, 20, null)]);
    }

    [Fact]
    public async Task The_list_has_the_numbers_without_entries()
    {
        _repository.ListAsync(5, null, Arg.Any<CancellationToken>()).Returns([Example()]);
        var endpoint = Factory.Create<ListReadings>(AsUser, Readings());

        await endpoint.HandleAsync(new ListReadingsRequest { TimeZone = Zone }, Ct);

        var reading = ((ReadingListResponse)endpoint.Response).Readings.Single();
        ShouldBeTheExample(reading.Numbers);
        (reading.Entries, reading.NextPage).ShouldBe((null, null));
        var json = JsonSerializer.Serialize(reading.Numbers, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.ShouldContain("\"perCalendarDay\":{\"pages\":15,\"finishOn\":\"2027-01-23\"}");
        json.ShouldContain("\"due\":{\"on\":\"2027-01-16\",\"pagesPerDay\":25,\"today\":10,\"overdueDays\":0}");
    }

    [Fact]
    public async Task Before_entries_come_last_and_say_so()
    {
        _repository.GetAsync(5, 3, Arg.Any<CancellationToken>())
            .Returns(Example() with { Entries = [new StoredEntry(1, Today, 1, 5), new StoredEntry(2, null, 3, 9)] });
        var endpoint = Factory.Create<GetReading>(AsUser, Readings());

        await endpoint.HandleAsync(new GetReadingRequest { Id = 3, TimeZone = Zone }, Ct);

        var entries = ((ReadingResponse)endpoint.Response).Entries!;
        entries.Select(e => (e.Id, e.Before, e.NewPages)).ShouldBe([(1, null, 2), (2, true, 7)]);
    }

    [Theory]
    [InlineData(ReadingWriteStatus.Ok, 201, 200)]
    [InlineData(ReadingWriteStatus.NotFound, 404, 404)]
    [InlineData(ReadingWriteStatus.Closed, 409, 409)]
    [InlineData(ReadingWriteStatus.OutsideBook, 400, 400)]
    [InlineData(ReadingWriteStatus.FutureDate, 400, 400)]
    public async Task An_entry_write_gets_its_status_and_the_new_numbers(ReadingWriteStatus result, int created, int changed)
    {
        var write = new ReadingWrite(result, result == ReadingWriteStatus.Ok ? Example() : null);
        _repository.AddEntryAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(write);
        _repository.UpdateEntryAsync(default, default, default, default!, default!, default, default).ReturnsForAnyArgs(write);
        _repository.DeleteEntryAsync(default, default, default, default).ReturnsForAnyArgs(write);
        var service = Readings();
        var post = Factory.Create<CreateEntry>(AsUser, service);
        var put = Factory.Create<UpdateEntry>(AsUser, service);
        var delete = Factory.Create<DeleteEntry>(AsUser, service);

        await post.HandleAsync(Entry(), Ct);
        await put.HandleAsync(Entry(), Ct);
        await delete.HandleAsync(new DeleteReadingEntryRequest { Id = 3, EntryId = 13, TimeZone = Zone }, Ct);

        post.HttpContext.Response.StatusCode.ShouldBe(created);
        put.HttpContext.Response.StatusCode.ShouldBe(changed);
        delete.HttpContext.Response.StatusCode.ShouldBe(changed);
        if (result == ReadingWriteStatus.Ok) ShouldBeTheExample(((ReadingResponse)post.Response).Numbers);
        // The caller is the one of the session.
        await _repository.Received(1).AddEntryAsync(5, 3, new ReadingEntryData(Today, new PageRange(41, 60)), Zone, Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
        await _repository.Received(1).DeleteEntryAsync(5, 3, 13, Arg.Any<CancellationToken>());
    }
}
