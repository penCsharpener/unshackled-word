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
        _repository.CreateAsync(default, default!, default!, default, default).ReturnsForAnyArgs(new ReadingWrite(ReadingWriteStatus.Ok));
        _repository.UpdateAsync(default, default, default!, default!, default, default).ReturnsForAnyArgs(new ReadingWrite(ReadingWriteStatus.Ok));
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

    [Fact]
    public async Task The_state_filter_is_checked()
    {
        (await _service.ListAsync(5, "done", Ct)).Problem!.Code.ShouldBe(LibraryErrorCodes.State);
        (await _service.ListAsync(5, " ", Ct)).Status.ShouldBe(LibraryStatus.Ok);

        await _repository.Received(1).ListAsync(5, null, Arg.Any<CancellationToken>());
    }
}
