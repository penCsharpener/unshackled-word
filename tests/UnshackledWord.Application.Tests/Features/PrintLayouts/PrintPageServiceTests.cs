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
    [InlineData("proposed")]
    public async Task Save_ByANonMaintainer_ShouldSuggest_AndClearStayRefused(string state)
    {
        Stored(state);
        Proposing(state);

        var save = await SaveAsync(Author, At);
        var clear = await _service.ClearAsync(1, 2, Author, At, Ct);

        save.Status.ShouldBe(PrintLayoutStatus.Ok);
        save.Proposal!.State.ShouldBe("pending");
        save.Proposal.Content.LineCount.ShouldBe(20);
        save.Response.ShouldBeNull();
        clear.Status.ShouldBe(PrintLayoutStatus.Forbidden);
        clear.Problem!.Code.ShouldBe("notAllowed");
        await _repository.DidNotReceiveWithAnyArgs().ApplyPageAsync(default, default, default!, default, default!, default);
    }

    [Fact]
    public async Task Save_ByANonMaintainerFromAnOlderState_ShouldBeStale()
    {
        Proposing("active");

        var outcome = await SaveAsync(Author, null);

        outcome.Status.ShouldBe(PrintLayoutStatus.Conflict);
        outcome.Problem!.Code.ShouldBe("stale");
    }

    [Fact]
    public async Task Save_ToARejectedEdition_ShouldBeRefused_AlsoForItsAuthor()
    {
        Stored("rejected");
        Proposing("rejected");

        var outcome = await SaveAsync(Author, At);

        outcome.Problem!.Code.ShouldBe("layoutRejected");
        (await SaveAsync(Stranger, At)).Status.ShouldBe(PrintLayoutStatus.NotFound);
    }

    [Fact]
    public async Task Get_ShouldShowOnlyTheCallersOwnPendingSuggestion()
    {
        _repository.GetPendingProposalAsync(1, 2, 7, Arg.Any<CancellationToken>()).Returns(Proposal(new PrintPageContent { LineCount = 20 }, At));

        (await _service.GetAsync(1, 2, Author, Ct)).Response!.Pending!.Content.LineCount.ShouldBe(20);
        (await _service.GetAsync(1, 2, Stranger, Ct)).Response!.Pending.ShouldBeNull();
        (await _service.GetAsync(1, 2, Anonymous, Ct)).Response!.Pending.ShouldBeNull();
    }

    [Fact]
    public async Task Get_ShouldCallTheOwnSuggestionStale_WhenAParagraphWasAddedOnThePage()
    {
        // like the review list: accepting page 1 recorded where page 2 begins, somebody added a paragraph since
        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs([new RecordedPage(2, null, At)]);
        _repository.GetColumnsAsync(default, default).ReturnsForAnyArgs([new RecordedColumn(2, 1, 1_001_001, 6, "abc")]);
        var content = new PrintPageContent { Columns = [new PrintPageColumnRequest { Column = 1, HebRefId = 1_001_001, Position = 6 }] };
        _repository.GetPendingProposalAsync(1, 2, 7, Arg.Any<CancellationToken>()).Returns(Proposal(content, null));

        (await _service.GetAsync(1, 2, Author, Ct)).Response!.Pending!.Stale.ShouldBeFalse();

        _repository.GetBreaksAsync(default, default).ReturnsForAnyArgs([new RecordedBreak(1_001_001, 9, 0, "abc")]);
        (await _service.GetAsync(1, 2, Author, Ct)).Response!.Pending!.Stale.ShouldBeTrue();
    }

    private static PrintPageProposal Proposal(PrintPageContent content, DateTimeOffset? at) =>
        new(5, 1, 2, new PrintProposedPage(content, null), at, 7, At, "pending", null, null, "A", "active", "Author");

    private void Proposing(string state) =>
        _repository.ProposePageAsync(default, default, default, default!, default!, default).ReturnsForAnyArgs(call =>
        {
            var plan = call.Arg<Func<PrintLayout, PrintRecorded, PrintPagePlan>>()(Layout(state), new PrintRecorded([], [], [new RecordedPage(2, 30, At)]));
            return plan.Status == PrintLayoutStatus.Ok
                ? new PrintProposalWrite(Proposal: Proposal(call.Arg<PrintPageContent>(), At))
                : new PrintProposalWrite(plan);
        });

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
