using UnshackledWord.Application.Features.Reading;
using UnshackledWord.Domain.WebApi.Reading;

namespace UnshackledWord.Application.Tests.Features.Reading;

public class ReadingServiceTests
{
    private readonly IReadingRepository _repository = Substitute.For<IReadingRepository>();
    private readonly MarkChapterReadingRequestValidator _validator = new();

    [Theory]
    [InlineData(null, "Durchgang")]
    [InlineData("de", "Durchgang")]
    [InlineData("en", "Read-through")]
    public async Task Mark_ShouldTranslateVersesToIdsAndBack(string? language, string prefix)
    {
        _repository.MarkAsync(7, null, Arg.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 19119176, 19119002 })), true, prefix, Arg.Any<CancellationToken>())
            .Returns(new ReadingMarkResult(ReadingStatus.Ok, 3, [19119176, 19119002]));

        var (status, response) = await new ReadingService(_repository).MarkAsync(7,
            new MarkChapterReadingRequest { BookId = 19, Chapter = 119, Verses = [176, 2], Read = true, Language = language }, TestContext.Current.CancellationToken);

        status.ShouldBe(ReadingStatus.Ok);
        response.PassId.ShouldBe(3);
        response.Changed.ShouldBe([2, 176]);
    }

    [Theory]
    [InlineData(null, 19000000, 19999999)]
    [InlineData(119, 19119000, 19119999)]
    public async Task MarkBook_ShouldAskForTheWholeBookOrOneChapter(int? chapter, int from, int to)
    {
        _repository.MarkRangeAsync(7, 3, from, to, false, "Durchgang", Arg.Any<CancellationToken>())
            .Returns(new ReadingMarkResult(ReadingStatus.Ok, 3, [19119001, 19119002]));

        var (status, response) = await new ReadingService(_repository).MarkBookAsync(7,
            new MarkBookReadingRequest { BookId = 19, Chapter = chapter, PassId = 3, Read = false }, TestContext.Current.CancellationToken);

        status.ShouldBe(ReadingStatus.Ok);
        response.Changed.ShouldBe(2);
    }

    [Fact]
    public async Task GetChapter_ShouldAskForExactlyOneChapter()
    {
        _repository.GetChapterAsync(7, null, 43003000, 43003999, Arg.Any<CancellationToken>()).Returns(new ReadingChapter(3, "Durchgang 1", [43003001, 43003016]));

        var response = await new ReadingService(_repository).GetChapterAsync(7, new GetChapterReadingRequest { BookId = 43, Chapter = 3 }, TestContext.Current.CancellationToken);

        response!.Verses.ShouldBe([1, 16]);
    }

    public static TheoryData<string, MarkChapterReadingRequest> RefusedRequests => new()
    {
        { "no verses", new() { BookId = 43, Chapter = 3, Read = true } },
        { "read missing", new() { BookId = 43, Chapter = 3, Verses = [1] } },
        { "verse 0", new() { BookId = 43, Chapter = 3, Verses = [0], Read = true } },
        { "verse of another chapter", new() { BookId = 43, Chapter = 3, Verses = [1001], Read = true } },
        { "duplicate", new() { BookId = 43, Chapter = 3, Verses = [1, 1], Read = true } },
        { "book 67", new() { BookId = 67, Chapter = 3, Verses = [1], Read = true } },
        { "language", new() { BookId = 43, Chapter = 3, Verses = [1], Read = true, Language = "fr" } },
    };

    [Theory]
    [MemberData(nameof(RefusedRequests))]
    public void Validator_ShouldRefuse(string name, MarkChapterReadingRequest request) => _validator.Validate(request).IsValid.ShouldBeFalse(name);

    [Fact]
    public void Validator_ShouldAcceptTheLongestChapter() =>
        _validator.Validate(new MarkChapterReadingRequest { BookId = 19, Chapter = 119, Verses = [.. Enumerable.Range(1, 176)], Read = true }).IsValid.ShouldBeTrue();

    [Fact]
    public async Task ListPasses_ShouldMapEveryReadThrough()
    {
        var started = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        _repository.ListPassesAsync(7, Arg.Any<CancellationToken>()).Returns([
            new ReadingPass(1, "Durchgang 1", false, started, started.AddDays(9), 31169, 31169),
            new ReadingPass(2, "2027", true, started.AddDays(10), null, 12, 31169),
        ]);

        var response = await new ReadingService(_repository).ListPassesAsync(7, TestContext.Current.CancellationToken);

        response.Passes.Select(p => (p.Id, p.Name, p.IsActive, p.ReadVerses, p.TotalVerses)).ShouldBe([(1, "Durchgang 1", false, 31169, 31169), (2, "2027", true, 12, 31169)]);
        response.Passes[0].FinishedAt.ShouldBe(started.AddDays(9));
        response.Passes[1].FinishedAt.ShouldBeNull();
    }

    [Fact]
    public async Task GetOverview_ShouldGroupChaptersPerBook_AndReturnNullForAForeignPass()
    {
        var pass = new ReadingPass(2, "2027", true, DateTime.UtcNow, null, 3, 5);
        _repository.GetOverviewAsync(7, 2, Arg.Any<CancellationToken>()).Returns(new ReadingOverview(pass, [
            new ReadingChapterCount(1, 1, 1, 2), new ReadingChapterCount(1, 2, 0, 1), new ReadingChapterCount(2, 1, 2, 2),
        ], 2_001_005));
        var service = new ReadingService(_repository);

        var response = (await service.GetOverviewAsync(7, 2, TestContext.Current.CancellationToken))!;

        response.Read.ShouldBe(3);
        (response.LastChapter!.BookId, response.LastChapter.Chapter).ShouldBe((2, 1));
        response.Total.ShouldBe(5);
        response.Books.Select(b => (b.BookId, b.Read, b.Total, b.Chapters.Count)).ShouldBe([(1, 1, 3, 2), (2, 2, 2, 1)]);
        response.Books[0].Chapters[1].Chapter.ShouldBe(2);
        (await service.GetOverviewAsync(7, 99, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task CreateAndUpdate_ShouldTrimTheName()
    {
        var pass = new ReadingPass(4, "2027", true, DateTime.UtcNow, null, 0, 31169);
        _repository.CreatePassAsync(7, "2027", Arg.Any<CancellationToken>()).Returns(pass);
        _repository.UpdatePassAsync(7, 4, Arg.Is<ReadingPassChange>(c => c.Name == "Neu" && c.Active == true && c.Finished == null), Arg.Any<CancellationToken>()).Returns(pass);
        var service = new ReadingService(_repository);

        (await service.CreatePassAsync(7, new CreateReadingPassRequest { Name = "  2027 " }, TestContext.Current.CancellationToken)).Id.ShouldBe(4);
        (await service.UpdatePassAsync(7, new UpdateReadingPassRequest { Id = 4, Name = " Neu ", Active = true }, TestContext.Current.CancellationToken))!.Id.ShouldBe(4);
        (await service.UpdatePassAsync(7, new UpdateReadingPassRequest { Id = 5, Finished = true }, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    public static TheoryData<string, CreateReadingPassRequest> RefusedNames => new()
    {
        { "empty", new() { Name = "" } },
        { "blank", new() { Name = "   " } },
        { "81 characters", new() { Name = new string('x', 81) } },
    };

    [Theory]
    [MemberData(nameof(RefusedNames))]
    public void CreateValidator_ShouldRefuseBadNames(string name, CreateReadingPassRequest request) => new CreateReadingPassRequestValidator().Validate(request).IsValid.ShouldBeFalse(name);

    [Fact]
    public void CreateValidator_ShouldAcceptAnEightyCharacterNameAroundSpaces() =>
        new CreateReadingPassRequestValidator().Validate(new CreateReadingPassRequest { Name = " " + new string('x', 80) + " " }).IsValid.ShouldBeTrue();

    public static TheoryData<string, UpdateReadingPassRequest> RefusedUpdates => new()
    {
        { "nothing", new() { Id = 1 } },
        { "id 0", new() { Id = 0, Active = true } },
        { "blank name", new() { Id = 1, Name = " " } },
        { "long name", new() { Id = 1, Name = new string('x', 81) } },
        { "active false", new() { Id = 1, Active = false } },
        { "active and finished", new() { Id = 1, Active = true, Finished = true } },
    };

    [Theory]
    [MemberData(nameof(RefusedUpdates))]
    public void UpdateValidator_ShouldRefuse(string name, UpdateReadingPassRequest request) => new UpdateReadingPassRequestValidator().Validate(request).IsValid.ShouldBeFalse(name);

    [Theory]
    [InlineData(true, null, null)]
    [InlineData(null, true, null)]
    [InlineData(null, false, null)]
    [InlineData(null, null, "Neu")]
    public void UpdateValidator_ShouldAcceptOneChange(bool? active, bool? finished, string? name) =>
        new UpdateReadingPassRequestValidator().Validate(new UpdateReadingPassRequest { Id = 1, Active = active, Finished = finished, Name = name }).IsValid.ShouldBeTrue();

    [Fact]
    public async Task Delete_ShouldPassTheUserAlong()
    {
        _repository.DeletePassAsync(7, 4, Arg.Any<CancellationToken>()).Returns(true);

        (await new ReadingService(_repository).DeletePassAsync(7, 4, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await new ReadingService(_repository).DeletePassAsync(8, 4, TestContext.Current.CancellationToken)).ShouldBeFalse();
    }
}

