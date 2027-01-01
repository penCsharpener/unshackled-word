using UnshackledWord.Application.Features.Books;
using UnshackledWord.Application.Features.Dashboard;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Tests.Features.Books;

/// <summary>Roadmap 0047.4: the checks of a request before the repository is asked.</summary>
public class ReadingServiceTests
{
    private readonly IReadingRepository _repository = Substitute.For<IReadingRepository>();
    private readonly IActivityRepository _timeZones = Substitute.For<IActivityRepository>();
    private readonly ReadingService _service;

    public ReadingServiceTests()
    {
        _timeZones.TimeZoneExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var stored = new StoredReading(1, "open", 1, 10, null, null, DateTimeOffset.UnixEpoch, new ReadingBookResponse(1, "T", null, [], 1, 10), []);
        var ok = new ReadingWrite(ReadingWriteStatus.Ok, stored);
        _repository.CreateAsync(default, default!, default!, default, default).ReturnsForAnyArgs(ok);
        _repository.UpdateAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(ok);
        _repository.AddEntryAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(ok);
        _service = new ReadingService(_repository, _timeZones, TimeProvider.System);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, null, null, "Europe/Berlin", null)]
    [InlineData("finished", 1, 10, "Asia/Calcutta", null)]
    [InlineData("abandoned", null, null, "Europe/Berlin", LibraryErrorCodes.State)]
    [InlineData(null, 0, null, "Europe/Berlin", LibraryErrorCodes.Pages)]
    [InlineData(null, null, 10001, "Europe/Berlin", LibraryErrorCodes.Pages)]
    [InlineData(null, null, null, null, LibraryErrorCodes.TimeZone)]
    [InlineData(null, null, null, "+02:00", LibraryErrorCodes.TimeZone)]
    [InlineData(null, null, null, "Mars/Olympus", LibraryErrorCodes.TimeZone)]
    public async Task A_new_reading_is_checked(string? state, int? from, int? to, string? timeZone, string? refusal)
    {
        var outcome = await _service.CreateAsync(5,
            new CreateReadingRequest { BookId = 1, State = state, FromPage = from, ToPage = to, TimeZone = timeZone }, Ct);

        outcome.Problem?.Code.ShouldBe(refusal);
        outcome.Status.ShouldBe(refusal is null ? LibraryStatus.Ok : LibraryStatus.Invalid);
    }

    [Theory]
    [InlineData("open", 1, 10, null)]
    [InlineData(null, 1, 10, LibraryErrorCodes.State)]
    [InlineData("done", 1, 10, LibraryErrorCodes.State)]
    [InlineData("open", null, 10, LibraryErrorCodes.Pages)]
    [InlineData("open", 1, null, LibraryErrorCodes.Pages)]
    public async Task A_change_needs_range_and_state(string? state, int? from, int? to, string? refusal)
    {
        var outcome = await _service.UpdateAsync(5, 1,
            new UpdateReadingRequest { State = state, FromPage = from, ToPage = to, TimeZone = "Europe/Berlin" }, Ct);

        outcome.Problem?.Code.ShouldBe(refusal);
    }

    [Fact]
    public async Task A_zone_the_database_does_not_know_is_refused()
    {
        _timeZones.TimeZoneExistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var outcome = await _service.CreateAsync(5, new CreateReadingRequest { BookId = 1, TimeZone = "Europe/Berlin" }, Ct);

        outcome.Problem!.Code.ShouldBe(LibraryErrorCodes.TimeZone);
        await _repository.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default, default);
    }

    [Theory]
    [InlineData(1, 10, "2027-01-01", null, null)]
    [InlineData(1, 10, null, true, null)]
    [InlineData(5, 5, "2027-01-01", false, null)]
    [InlineData(1, 10, "2027-01-01", true, LibraryErrorCodes.ReadOn)]
    [InlineData(1, 10, null, null, LibraryErrorCodes.ReadOn)]
    [InlineData(1, 10, null, false, LibraryErrorCodes.ReadOn)]
    [InlineData(null, 10, null, true, LibraryErrorCodes.Pages)]
    [InlineData(1, null, null, true, LibraryErrorCodes.Pages)]
    [InlineData(0, 10, null, true, LibraryErrorCodes.Pages)]
    [InlineData(11, 10, null, true, LibraryErrorCodes.Pages)]
    public async Task An_entry_needs_pages_and_either_a_day_or_before(int? from, int? to, string? day, bool? before, string? refusal)
    {
        var request = new ReadingEntryRequest
        {
            Id = 1, FromPage = from, ToPage = to, ReadOn = day is null ? null : DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture),
            Before = before, TimeZone = "Europe/Berlin",
        };

        var outcome = await _service.AddEntryAsync(5, request, Ct);

        outcome.Problem?.Code.ShouldBe(refusal);
        outcome.Status.ShouldBe(refusal is null ? LibraryStatus.Ok : LibraryStatus.Invalid);
    }

    [Fact]
    public async Task The_state_filter_is_checked()
    {
        _repository.ListAsync(default, default, default).ReturnsForAnyArgs([]);
        ListReadingsRequest Request(string state) => new() { State = state, TimeZone = "Europe/Berlin" };

        (await _service.ListAsync(5, Request("done"), Ct)).Problem!.Code.ShouldBe(LibraryErrorCodes.State);
        (await _service.ListAsync(5, Request(" "), Ct)).Status.ShouldBe(LibraryStatus.Ok);
        (await _service.ListAsync(5, new ListReadingsRequest(), Ct)).Problem!.Code.ShouldBe(LibraryErrorCodes.TimeZone);

        await _repository.Received(1).ListAsync(5, null, Arg.Any<CancellationToken>());
    }
}
