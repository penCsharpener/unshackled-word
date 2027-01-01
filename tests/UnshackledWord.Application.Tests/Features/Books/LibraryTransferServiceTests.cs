using System.Text;
using System.Text.Json;
using NSubstitute;
using Shouldly;
using UnshackledWord.Application.Features.Books;
using UnshackledWord.Domain.WebApi.Books;
using Xunit;

namespace UnshackledWord.Application.Tests.Features.Books;

public class LibraryTransferServiceTests
{
    private const string Valid = """{"title":"T","authors":[{"lastName":"L"}],"firstPage":1,"lastPage":10}""";

    private readonly ILibraryTransferRepository _repository = Substitute.For<ILibraryTransferRepository>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private LibraryTransferService Service() => new(_repository, TimeProvider.System);

    private static string File(params string[] books) =>
        $$"""{"format":"unshackled-word.library","formatVersion":1,"books":[{{string.Join(',', books)}}]}""";

    private IReadOnlyList<FileBook> _read = [];

    public LibraryTransferServiceTests()
    {
        _repository.ImportAsync(default, default!, default, default, default).ReturnsForAnyArgs(call =>
        {
            _read = call.Arg<IReadOnlyList<FileBook>>();

            return new LibraryImportResult(_read.Select(b => new FileBookMatch(b, new LibraryMatch(LibraryMatchKind.New))).ToList(), _read.Count, 1, 0);
        });
    }

    private Task<LibraryOutcome<LibraryImportResponse>> ImportAsync(byte[] content) => Service().ImportAsync(1, content, true, Ct);

    private Task<LibraryOutcome<LibraryImportResponse>> ImportAsync(string content) => ImportAsync(Encoding.UTF8.GetBytes(content));

    [Theory]
    [InlineData("", "fileFormat")]
    [InlineData("\u0089PNG\r\n", "fileFormat")]
    [InlineData("[]", "fileFormat")]
    [InlineData("""{"format":"unshackled-word.my-books","formatVersion":1,"books":[]}""", "fileFormat")]
    [InlineData("""{"format":"unshackled-word.library","formatVersion":2,"books":[]}""", "fileVersion")]
    [InlineData("""{"format":"unshackled-word.library","formatVersion":"1","books":[]}""", "fileVersion")]
    [InlineData("""{"format":"unshackled-word.library","formatVersion":1}""", "fileFormat")]
    public async Task A_wrong_file_is_refused_as_a_whole(string content, string code)
    {
        var outcome = await ImportAsync(content);

        outcome.Status.ShouldBe(LibraryStatus.Invalid);
        outcome.Problem!.Code.ShouldBe(code);
        await _repository.DidNotReceiveWithAnyArgs().ImportAsync(default, default!, default, default, default);
    }

    [Fact]
    public async Task The_limits_of_size_and_count()
    {
        (await ImportAsync(new byte[LibraryTransferService.MaxFileBytes + 1])).Problem!.Code.ShouldBe("fileTooLarge");
        (await ImportAsync(File(Enumerable.Repeat("1", LibraryTransferService.MaxBooks + 1).ToArray()))).Problem!.Code.ShouldBe("tooManyBooks");
        (await ImportAsync(File(Enumerable.Repeat(Valid, LibraryTransferService.MaxBooks).ToArray()))).Response!.AddedBooks
            .ShouldBe(LibraryTransferService.MaxBooks);
    }

    [Theory]
    [InlineData("5", "format")]
    [InlineData("null", "format")]
    [InlineData("""{"title":"T","firstPage":"x"}""", "format")]
    [InlineData("""{"title":"\ud800","authors":[{"lastName":"L"}],"firstPage":1,"lastPage":10}""", "format")]
    [InlineData("""{"title":" ","authors":[{"lastName":"L"}],"firstPage":1,"lastPage":10}""", "title")]
    [InlineData("""{"title":"T","authors":[],"firstPage":1,"lastPage":10}""", "authors")]
    [InlineData("""{"title":"T","authors":[null],"firstPage":1,"lastPage":10}""", "lastName")]
    [InlineData("""{"title":"T","authors":[{"lastName":"L"},{"lastName":"l "}],"firstPage":1,"lastPage":10}""", "duplicateAuthor")]
    [InlineData("""{"title":"T","authors":[{"lastName":"L"}],"publisher":{"name":""},"firstPage":1,"lastPage":10}""", "name")]
    [InlineData("""{"title":"T","authors":[{"lastName":"L"}]}""", "pages")]
    [InlineData("""{"title":"T","authors":[{"lastName":"L"}],"firstPage":1,"lastPage":10,"year":1200}""", "year")]
    [InlineData("""{"title":"T","authors":[{"lastName":"L"}],"firstPage":1,"lastPage":10,"isbns":["9780000000001"]}""", "isbnCheckDigit")]
    [InlineData("""{"title":"T","authors":[{"lastName":"L"}],"firstPage":1,"lastPage":10,"isbns":["abc"]}""", "isbnFormat")]
    public async Task An_invalid_book_is_dropped_and_the_others_go_on(string book, string field)
    {
        var response = (await ImportAsync(File(book, Valid))).Response!;

        response.AddedBooks.ShouldBe(1);
        var dropped = response.Dropped.ShouldHaveSingleItem();
        (dropped.Position, dropped.Reason, dropped.Field).ShouldBe((1, "invalid", field));
    }

    [Fact]
    public async Task A_book_is_cleaned_like_in_the_form_and_a_bom_is_accepted()
    {
        var content = File("""
            {"title":" T\u0000 ","subtitle":" ","authors":[{"lastName":" L ","firstName":""}],"publisher":{"name":" P "},
             "firstPage":1,"lastPage":10,"isbns":["3-16-148410-X",""]}
            """);

        await ImportAsync([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(content)]);

        var book = _read.ShouldHaveSingleItem();
        (book.Title, book.Subtitle, book.Publisher!.Name).ShouldBe(("T", null, "P"));
        book.Authors.ShouldBe([new AuthorData("L", null, null)]);
        book.Isbns.ShouldBe(["9783161484100"]);
    }

    [Fact]
    public async Task The_export_has_the_head_and_no_ids()
    {
        _repository.ExportBooksAsync(default).ReturnsForAnyArgs(
        [
            new LibraryFileBook { Title = "Über", Authors = [new LibraryFileAuthor("L", null, null)], FirstPage = 1, LastPage = 2, Isbns = [] },
        ]);

        var (content, fileName) = (await Service().ExportAsync("1.2.3", Ct)).Response!;

        fileName.ShouldMatch(@"^library-\d{8}-\d{6}\.json$");
        var text = Encoding.UTF8.GetString(content);
        text.ShouldStartWith("{\n  \"format\": \"unshackled-word.library\",\n  \"formatVersion\": 1,\n");
        text.ShouldContain("\"title\": \"Über\"");
        using var json = JsonDocument.Parse(content);
        Names(json.RootElement).Distinct().Order().ShouldBe(new[]
        {
            "appVersion", "authors", "books", "description", "edition", "exportedAt", "firstName", "firstPage", "format", "formatVersion", "isbns",
            "lastName", "lastPage", "note", "publisher", "subtitle", "title", "year",
        }.Order());

        // what is exported is read again
        (await ImportAsync(content)).Response!.AddedBooks.ShouldBe(1);
    }

    [Fact]
    public async Task The_export_refuses_what_the_import_would_not_take()
    {
        var book = new LibraryFileBook { Title = "T", Authors = [], Isbns = [] };
        _repository.ExportBooksAsync(default).ReturnsForAnyArgs(Enumerable.Repeat(book, LibraryTransferService.MaxBooks + 1).ToList());

        var outcome = await Service().ExportAsync("1.2.3", Ct);

        (outcome.Status, outcome.Problem!.Code).ShouldBe((LibraryStatus.Conflict, "tooManyBooks"));

        var large = book with { Description = new string('x', LibraryTransferService.MaxFileBytes) };
        _repository.ExportBooksAsync(default).ReturnsForAnyArgs([large]);

        (await Service().ExportAsync("1.2.3", Ct)).Problem!.Code.ShouldBe("fileTooLarge");
    }

    private static IEnumerable<string> Names(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => Names(p.Value).Prepend(p.Name)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Names),
        _ => [],
    };
}
