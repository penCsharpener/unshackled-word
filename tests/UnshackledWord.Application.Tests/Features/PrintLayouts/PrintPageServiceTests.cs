using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Tests.Features.PrintLayouts;

/// <summary>Roadmap 0040.10: who may read and write a page, and the stale check.</summary>
public class PrintPageServiceTests
{
    private static readonly PrintLayoutCaller Anonymous = new(null, false);
    private static readonly PrintLayoutCaller Author = new(7, false);
    private static readonly PrintLayoutCaller Stranger = new(8, false);
    private static readonly PrintLayoutCaller Maintainer = new(1, true);
    private static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly IPrintLayoutRepository _repository = Substitute.For<IPrintLayoutRepository>();
    private readonly PrintPageService _service;
    private PrintPagePlan? _plan;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PrintPageServiceTests()
    {
        var reader = Substitute.For<IPrintBibleTextReader>();
        reader.ReadAsync(default).ReturnsForAnyArgs(Enumerable.Range(1, 20).Select(i => new PrintTextWord(1_001_001, i, "abc")));
        _service = new PrintPageService(_repository, reader, new PrintLayoutColumnsCache(TimeProvider.System));
        Stored("active");
        _repository.GetColumnsAsync(default, default).ReturnsForAnyArgs([]);
        _repository.GetBreaksAsync(default, default).ReturnsForAnyArgs([]);
        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs([new RecordedPage(2, 30, At)]);
        // the plan runs inside the repository, against the locked rows
        _repository.ApplyPageAsync(default, default, default!, default, default!, default).ReturnsForAnyArgs(call =>
        {
            _plan = call.Arg<Func<PrintLayout, PrintRecorded, PrintPagePlan>>()(Layout("active"), new PrintRecorded([], [], [new RecordedPage(2, 30, At)]));
            return _plan.Status == PrintLayoutStatus.Ok ? new PrintPageWrite(Changed: true) : new PrintPageWrite(_plan);
        });
    }

    private static PrintLayout Layout(string state) =>
        new(1, new PrintLayoutData("A", 1, 4, 1, 40, 20m, false, "continuous", true, false, [], state), 7, 0, At);

    private void Stored(string state) => _repository.GetAsync(1, Arg.Any<CancellationToken>()).Returns(Layout(state));

    private Task<PrintPageOutcome> SaveAsync(PrintLayoutCaller caller, DateTimeOffset? updatedAt) =>
        _service.SaveAsync(1, 2, caller, updatedAt, new PrintPageContent { LineCount = 20 }, Ct);

    [Fact]
    public async Task Save_ByAMaintainer_ShouldAnswerThePage()
    {
        var outcome = await SaveAsync(Maintainer, At);

        outcome.Status.ShouldBe(PrintLayoutStatus.Ok);
        outcome.Changed.ShouldBeTrue();
        outcome.Response!.Page.ShouldBe(2);
        _plan!.After!.LineCount.ShouldBe(20);
        await _repository.Received().ApplyPageAsync(1, 2, Arg.Any<Func<PrintLayout, PrintRecorded, PrintPagePlan>>(), 1, "edit", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    public async Task Save_FromAnOlderState_ShouldAnswer409WithTheCurrentPage(int? seconds)
    {
        var outcome = await SaveAsync(Maintainer, seconds is { } s ? At.AddSeconds(s) : null);

        outcome.Status.ShouldBe(PrintLayoutStatus.Conflict);
        outcome.Problem!.Code.ShouldBe("stale");
        outcome.Problem.Current!.Page.ShouldBe(2);
    }

    [Theory]
    [InlineData("active")]
    // an author may suggest pages later (0040.12), not save them
    [InlineData("proposed")]
    public async Task Writes_ByANonMaintainer_ShouldBeRefused(string state)
    {
        Stored(state);

        var save = await SaveAsync(Author, At);
        var clear = await _service.ClearAsync(1, 2, Author, At, Ct);

        save.Status.ShouldBe(PrintLayoutStatus.Forbidden);
        save.Problem!.Code.ShouldBe("notAllowed");
        clear.Status.ShouldBe(PrintLayoutStatus.Forbidden);
        await _repository.DidNotReceiveWithAnyArgs().ApplyPageAsync(default, default, default!, default, default!, default);
    }

    [Fact]
    public async Task AnUnseenEdition_ShouldBeNotFound()
    {
        Stored("proposed");

        (await SaveAsync(Stranger, At)).Status.ShouldBe(PrintLayoutStatus.NotFound);
        (await _service.GetAsync(1, 2, Anonymous, Ct)).Status.ShouldBe(PrintLayoutStatus.NotFound);
        (await _service.GetAsync(1, 2, Author, Ct)).Status.ShouldBe(PrintLayoutStatus.Ok);
    }

    [Fact]
    public async Task Get_OutsideTheEdition_ShouldBeRefused()
    {
        var outcome = await _service.GetAsync(1, 9, Anonymous, Ct);

        outcome.Status.ShouldBe(PrintLayoutStatus.Invalid);
        outcome.Problem!.Code.ShouldBe("pageOutOfRange");
    }
}
