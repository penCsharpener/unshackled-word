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
}
