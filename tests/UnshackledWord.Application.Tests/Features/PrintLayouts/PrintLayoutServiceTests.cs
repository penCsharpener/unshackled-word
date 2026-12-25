using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Tests.Features.PrintLayouts;

/// <summary>Roadmap 0040.8: validation, ISBN handling, who may see and change an edition.</summary>
public class PrintLayoutServiceTests
{
    private static readonly PrintLayoutCaller Anonymous = new(null, false);
    private static readonly PrintLayoutCaller Author = new(5, false);
    private static readonly PrintLayoutCaller Stranger = new(6, false);
    private static readonly PrintLayoutCaller Maintainer = new(1, true);

    private readonly IPrintLayoutRepository _repository = Substitute.For<IPrintLayoutRepository>();
    private PrintLayoutService Service => new(_repository);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PrintLayoutServiceTests()
    {
        _repository.CreateAsync(default!, default!, default).ReturnsForAnyArgs(call =>
            new PrintLayoutWrite(PrintLayoutWriteStatus.Ok, new PrintLayout(1, call.Arg<PrintLayoutData>(), call.Arg<PrintLayoutCaller>()?.UserId, 0, default)));
    }

    private static SavePrintLayoutRequest Request(params string?[] isbns) => new()
    {
        Name = "  Taschenausgabe ", FirstPage = 1, LastPage = 1312, ColumnsPerPage = 2, LinesPerColumn = 50, ColumnWidthEm = 22.5m, Isbns = [.. isbns],
    };

    private static PrintLayout Stored(string state, int createdBy = 5) =>
        new(9, new PrintLayoutData("Theirs", 1, 100, 1, 40, 20m, false, "continuous", true, false, ["9783161484100"], state), createdBy, 0, default);

    [Theory]
    [InlineData(true, "active")]
    [InlineData(false, "proposed")]
    public async Task Create_ShouldSetTheStateByRole_AndNormalise(bool maintainer, string state)
    {
        var caller = maintainer ? Maintainer : Author;

        var outcome = await Service.CreateAsync(caller, Request("978-3-16-148410-0", "0-306-40615-2", "9780306406157"), Ct);

        outcome.Status.ShouldBe(PrintLayoutStatus.Ok);
        outcome.Response!.State.ShouldBe(state);
        outcome.Response.Name.ShouldBe("Taschenausgabe");
        outcome.Response.Isbns.ShouldBe(["9780306406157", "9783161484100"]);
        outcome.Response.BookStart.ShouldBe(PrintLayoutBookStarts.Continuous);
        outcome.Response.EvenPagesLeft.ShouldBeTrue();
        outcome.Response.OpenEstimatedPages.ShouldBeFalse();
    }

    [Fact]
    public async Task Create_ShouldKeepTheOptions_WithTheChaptersInNormalForm()
    {
        var request = Request();
        request.BookStart = "newRightPage";
        request.ChapterInMargin = true;
        request.IndentParagraphs = true;
        request.VersePerLineChapters = "20010 19001-19150 20011";

        var response = (await Service.CreateAsync(Maintainer, request, Ct)).Response!;

        (response.BookStart, response.ChapterInMargin, response.IndentParagraphs, response.VersePerLineChapters)
            .ShouldBe(("newRightPage", true, true, "19001-19150 20010-20011"));
    }

    [Theory]
    [InlineData("9783161484101", "isbnCheckDigit")]
    [InlineData("abc", "isbnFormat")]
    [InlineData(null, "isbnFormat")]
    public async Task Create_WithABadIsbn_ShouldRefuseAndNameIt(string? isbn, string code)
    {
        var outcome = await Service.CreateAsync(Maintainer, Request("9783161484100", isbn), Ct);

        outcome.Status.ShouldBe(PrintLayoutStatus.Invalid);
        outcome.Problem!.Code.ShouldBe(code);
        outcome.Problem.Isbn.ShouldBe(isbn ?? string.Empty);
        outcome.Problem.Message.ShouldNotBeNullOrWhiteSpace();
        await _repository.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!, default);
    }

    public static TheoryData<string, Action<SavePrintLayoutRequest>> BadFields() => new()
    {
        { "name", r => r.Name = " " },
        { "name", r => r.Name = null },
        { "name", r => r.Name = new string('a', 121) },
        { "pageRange", r => r.FirstPage = 0 },
        { "pageRange", r => r.LastPage = 0 },
        { "pageRange", r => r.LastPage = 10_001 },
        { "columnsPerPage", r => r.ColumnsPerPage = 3 },
        { "linesPerColumn", r => r.LinesPerColumn = 29 },
        { "linesPerColumn", r => r.LinesPerColumn = 71 },
        { "columnWidth", r => r.ColumnWidthEm = 15.9m },
        { "columnWidth", r => r.ColumnWidthEm = 44.1m },
        { "columnWidth", r => r.ColumnWidthEm = 22.25m },
        { "bookStart", r => r.BookStart = "somewhere" },
        { "verseChapters", r => r.VersePerLineChapters = "19151" },
        { "tooManyIsbns", r => r.Isbns = Enumerable.Repeat<string?>("9783161484100", 51).ToList() },
    };

    [Theory]
    [MemberData(nameof(BadFields))]
    public async Task Create_WithABadField_ShouldRefuseWithItsCode(string code, Action<SavePrintLayoutRequest> spoil)
    {
        var request = Request();
        spoil(request);

        var outcome = await Service.CreateAsync(Maintainer, request, Ct);

        outcome.Status.ShouldBe(PrintLayoutStatus.Invalid);
        outcome.Problem!.Code.ShouldBe(code);
    }

    [Theory]
    [InlineData(30, 16)]
    [InlineData(70, 44)]
    public async Task Create_AtTheLimits_ShouldBeAccepted(int lines, int width)
    {
        var request = Request();
        request.LinesPerColumn = lines;
        request.ColumnWidthEm = width;
        request.Name = new string('a', 120);
        request.LastPage = 1;

        (await Service.CreateAsync(Maintainer, request, Ct)).Status.ShouldBe(PrintLayoutStatus.Ok);
    }

    [Theory]
    [InlineData("active", null, PrintLayoutStatus.Ok)]
    [InlineData("proposed", null, PrintLayoutStatus.NotFound)]
    [InlineData("proposed", 6, PrintLayoutStatus.NotFound)]
    [InlineData("proposed", 5, PrintLayoutStatus.Ok)]
    [InlineData("rejected", 5, PrintLayoutStatus.Ok)]
    [InlineData("rejected", 6, PrintLayoutStatus.NotFound)]
    public async Task Get_ShouldHideWhatTheCallerMayNotSee(string state, int? userId, PrintLayoutStatus expected)
    {
        _repository.GetAsync(9, Arg.Any<CancellationToken>()).Returns(Stored(state));

        (await Service.GetAsync(9, new PrintLayoutCaller(userId, false), Ct)).Status.ShouldBe(expected);
        (await Service.GetAsync(9, Maintainer, Ct)).Status.ShouldBe(PrintLayoutStatus.Ok);
    }

    [Theory]
    [InlineData("active", 5, PrintLayoutStatus.Forbidden)]
    [InlineData("active", 6, PrintLayoutStatus.Forbidden)]
    [InlineData("proposed", 6, PrintLayoutStatus.NotFound)]
    public async Task UpdateAndDelete_ByOthers_ShouldNotWrite(string state, int userId, PrintLayoutStatus expected)
    {
        _repository.GetAsync(9, Arg.Any<CancellationToken>()).Returns(Stored(state));
        var caller = new PrintLayoutCaller(userId, false);

        (await Service.UpdateAsync(9, caller, Request(), Ct)).Status.ShouldBe(expected);
        (await Service.DeleteAsync(9, caller, Ct)).Status.ShouldBe(expected);
        await _repository.DidNotReceiveWithAnyArgs().UpdateAsync(default, default!, default!, default);
        await _repository.DidNotReceiveWithAnyArgs().DeleteAsync(default, default!, default);
    }

    [Fact]
    public async Task Update_ByTheAuthorWhileProposed_AndByAMaintainerAlways_ShouldWrite()
    {
        _repository.GetAsync(9, Arg.Any<CancellationToken>()).Returns(Stored("proposed"));
        _repository.UpdateAsync(default, default!, default!, default).ReturnsForAnyArgs(new PrintLayoutWrite(PrintLayoutWriteStatus.Ok, Stored("proposed")));

        (await Service.UpdateAsync(9, Author, Request(), Ct)).Status.ShouldBe(PrintLayoutStatus.Ok);
        (await Service.UpdateAsync(9, Maintainer, Request(), Ct)).Status.ShouldBe(PrintLayoutStatus.Ok);
    }

    [Theory]
    [InlineData("active", true)]
    [InlineData("proposed", false)]
    public async Task IsbnInUse_ShouldNameTheOtherEditionOnlyIfVisible(string state, bool named)
    {
        _repository.CreateAsync(default!, default!, default)
            .ReturnsForAnyArgs(new PrintLayoutWrite(PrintLayoutWriteStatus.IsbnInUse, Conflict: new PrintLayoutIsbnConflict("9783161484100", Stored(state))));

        var outcome = await Service.CreateAsync(Stranger, Request("9783161484100"), Ct);

        outcome.Status.ShouldBe(PrintLayoutStatus.Conflict);
        outcome.Problem!.Code.ShouldBe("isbnInUse");
        outcome.Problem.Isbn.ShouldBe("9783161484100");
        outcome.Problem.PrintLayoutName.ShouldBe(named ? "Theirs" : null);
        outcome.Problem.PrintLayoutId.ShouldBe(named ? 9 : null);
        outcome.Problem.Message.Contains("Theirs").ShouldBe(named);
    }

    [Fact]
    public async Task List_ShouldMarkOwnEditions()
    {
        _repository.ListAsync(Author, Arg.Any<CancellationToken>()).Returns([Stored("proposed"), Stored("active", createdBy: 1)]);

        var list = await Service.ListAsync(Author, Ct);

        list.PrintLayouts.Select(l => l.Own).ShouldBe([true, null]);
        Anonymous.CanSee(Stored("proposed")).ShouldBeFalse();
    }
}
