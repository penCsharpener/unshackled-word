using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;

namespace UnshackledWord.Application.Tests.Features.Books;

/// <summary>Roadmap 0047.2: the field rules, the normalisation and the refusals of the library services.</summary>
public class LibraryServiceTests
{
    private static readonly LibraryCaller Owner = new(7, false);

    private readonly ILibraryRepository _repository = Substitute.For<ILibraryRepository>();
    private readonly IReadingRepository _readings = Substitute.For<IReadingRepository>();
    private readonly BookService _books;
    private BookData? _stored;

    public LibraryServiceTests()
    {
        _books = new BookService(_repository, _readings, new Clock(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        _repository.CreateBookAsync(default!, default!, default).ReturnsForAnyArgs(call =>
        {
            _stored = call.Arg<BookData>();
            return new LibraryWrite<LibraryBook>(LibraryWriteStatus.Ok, new LibraryBook(1, _stored, [], null, 7));
        });
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static SaveBookRequest Request(Action<SaveBookRequest>? change = null)
    {
        var request = new SaveBookRequest { Title = "Olney Hymns", AuthorIds = [3, 2], FirstPage = 1, LastPage = 336 };
        change?.Invoke(request);
        return request;
    }

    [Fact]
    public async Task Create_ShouldTrim_StoreEmptyAsNull_KeepTheAuthorOrder_AndNormaliseTheIsbns()
    {
        var outcome = await _books.CreateAsync(Owner, Request(r =>
        {
            r.Title = "  Olney Hymns ";
            r.Subtitle = "   ";
            r.Edition = " 2nd ";
            r.Description = "";
            r.Isbns = ["3-16-148410-X", " ", "978 3 16 148410 0", "0-306-40615-2"];
        }), TestContext.Current.CancellationToken);

        outcome.Status.ShouldBe(LibraryStatus.Ok);
        outcome.Response!.CanEdit.ShouldBeTrue();
        _stored!.Title.ShouldBe("Olney Hymns");
        _stored.Subtitle.ShouldBeNull();
        _stored.Edition.ShouldBe("2nd");
        _stored.Description.ShouldBeNull();
        _stored.AuthorIds.ShouldBe([3, 2]);
        _stored.Isbns.ShouldBe(["9780306406157", "9783161484100"]);
    }

    public static TheoryData<string, Action<SaveBookRequest>> Invalid => new()
    {
        { "title", r => r.Title = " " },
        { "title", r => r.Title = new string('a', 201) },
        { "subtitle", r => r.Subtitle = new string('a', 201) },
        { "authors", r => r.AuthorIds = [] },
        { "authors", r => r.AuthorIds = null },
        { "duplicateAuthor", r => r.AuthorIds = [2, 2] },
        { "pages", r => r.FirstPage = 0 },
        { "pages", r => r.LastPage = 10_001 },
        { "pages", r => { r.FirstPage = 10; r.LastPage = 9; } },
        { "year", r => r.Year = 1399 },
        { "year", r => r.Year = 2029 },
        { "edition", r => r.Edition = new string('a', 41) },
        { "description", r => r.Description = new string('a', 1001) },
        { "tooManyIsbns", r => r.Isbns = Enumerable.Repeat("9783161484100", 11).ToList() },
        { "isbnFormat", r => r.Isbns = ["123"] },
        { "isbnCheckDigit", r => r.Isbns = ["9783161484101"] },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task Create_ShouldRefuseAnInvalidField(string code, Action<SaveBookRequest> change)
    {
        var outcome = await _books.CreateAsync(Owner, Request(change), TestContext.Current.CancellationToken);

        outcome.Status.ShouldBe(LibraryStatus.Invalid);
        outcome.Problem!.Code.ShouldBe(code);
        _repository.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1400)]
    [InlineData(2028)]
    [InlineData(null)]
    public async Task Create_ShouldAllowTheYearsFrom1400ToNextYear(int? year)
    {
        var outcome = await _books.CreateAsync(Owner, Request(r => { r.Year = year; r.LastPage = 10_000; }), TestContext.Current.CancellationToken);

        outcome.Status.ShouldBe(LibraryStatus.Ok);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(null, 1)]
    [InlineData(3, 3)]
    public async Task List_ShouldStartAtPageOne_AndTreatABlankQueryAsNone(int? page, int expected)
    {
        _repository.ListBooksAsync(default, default, default).ReturnsForAnyArgs(new LibraryBookPage([], 120));

        var list = await _books.ListAsync(Owner, "  ", page, TestContext.Current.CancellationToken);

        (list.Page, list.PageSize, list.Total).ShouldBe((expected, 50, 120));
        await _repository.Received(1).ListBooksAsync(null, expected, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Authors_And_Publishers_ShouldCheckTheirNames()
    {
        var authors = new AuthorService(_repository);
        var publishers = new PublisherService(_repository);
        var token = TestContext.Current.CancellationToken;

        (await authors.CreateAsync(Owner, new SaveAuthorRequest { FirstName = "John" }, token)).Problem!.Code.ShouldBe("lastName");
        (await authors.CreateAsync(Owner, new SaveAuthorRequest { LastName = "Newton", Note = new string('a', 61) }, token)).Problem!.Code.ShouldBe("note");
        (await publishers.CreateAsync(Owner, new SavePublisherRequest { Name = " " }, token)).Problem!.Code.ShouldBe("name");
        (await publishers.CreateAsync(Owner, new SavePublisherRequest { Name = "Oliver", Place = new string('a', 81) }, token)).Problem!.Code
            .ShouldBe("place");
        _repository.ReceivedCalls().ShouldBeEmpty();
    }
}
