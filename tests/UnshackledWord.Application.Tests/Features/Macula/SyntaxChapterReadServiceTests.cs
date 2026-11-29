using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Application.Tests.Features.Macula;

/// <summary>Roadmap 0033.5: book range, language and the HebRefId range handed to the repository.</summary>
public class SyntaxChapterReadServiceTests
{
    private sealed class FakeRepository : ISyntaxChapterRepository
    {
        public bool? Hebrew { get; private set; }
        public int From { get; private set; }
        public int To { get; private set; }
        public int Calls { get; private set; }

        public Task<SyntaxChapterRows> GetChapterAsync(bool hebrew, int fromHebRefId, int toHebRefId, CancellationToken token = default)
        {
            Calls++;
            Hebrew = hebrew;
            From = fromHebRefId;
            To = toHebRefId;
            return Task.FromResult(new SyntaxChapterRows());
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(67)]
    [InlineData(-1)]
    public async Task BookOutsideTheTestaments_IsNullWithoutReading(int book)
    {
        var repository = new FakeRepository();

        var response = await new SyntaxChapterReadService(repository).GetChapterAsync(book, 1, TestContext.Current.CancellationToken);

        response.ShouldBeNull();
        repository.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(1, true, "hebrew", 1001000, 1001999)]
    [InlineData(39, true, "hebrew", 39004000, 39004999)]
    [InlineData(40, false, "greek", 40001000, 40001999)]
    [InlineData(66, false, "greek", 66001000, 66001999)]
    public async Task ReadsTheLanguageAndChapterRangeOfTheBook(int book, bool hebrew, string language, int from, int to)
    {
        var repository = new FakeRepository();
        var chapter = from / 1000 % 1000;

        var response = await new SyntaxChapterReadService(repository).GetChapterAsync(book, chapter, TestContext.Current.CancellationToken);

        response.ShouldNotBeNull();
        response.Language.ShouldBe(language);
        response.Verses.ShouldBeEmpty();
        repository.Hebrew.ShouldBe(hebrew);
        repository.From.ShouldBe(from);
        repository.To.ShouldBe(to);
    }
}
