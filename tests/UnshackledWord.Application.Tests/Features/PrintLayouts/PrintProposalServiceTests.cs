using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Tests.Features.PrintLayouts;

/// <summary>Roadmap 0040.12: the review list shows both states of a page, and when a suggestion is stale.</summary>
public class PrintProposalServiceTests
{
    private static readonly PrintLayoutCaller Maintainer = new(1, true);
    private static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly IPrintLayoutRepository _repository = Substitute.For<IPrintLayoutRepository>();
    private readonly PrintProposalService _service;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PrintProposalServiceTests()
    {
        var reader = Substitute.For<IPrintBibleTextReader>();
        reader.ReadAsync(default).ReturnsForAnyArgs(Enumerable.Range(1, 20).Select(i => new PrintTextWord(1_001_001, i, "abc")));
        _service = new PrintProposalService(_repository, reader, new PrintLayoutColumnsCache(TimeProvider.System));
        _repository.GetAsync(1, Arg.Any<CancellationToken>()).Returns(new PrintLayout(1,
            new PrintLayoutData("A", 1, 4, 1, 40, 20m, false, "continuous", true, false, [], "active"), 7, 0, At));
        _repository.GetColumnsAsync(default, default).ReturnsForAnyArgs([]);
        _repository.GetBreaksAsync(default, default).ReturnsForAnyArgs([]);
        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs([new RecordedPage(2, 30, At)]);
        _repository.GetProposedLayoutsAsync(default, default).ReturnsForAnyArgs([]);
    }

    private static PrintPageProposal Proposal(int lines, DateTimeOffset? baseUpdatedAt, PrintWordRequest? next = null) =>
        new(5, 1, 2, new PrintProposedPage(new PrintPageContent { LineCount = lines, NextPage = next }, null), baseUpdatedAt, 7, At, "pending", null,
            null, "A", "active", "Author");

    private async Task<PrintPageReviewItemResponse> ReviewAsync(PrintPageProposal proposal)
    {
        _repository.GetPendingProposalsAsync(default, default, default).ReturnsForAnyArgs(([proposal], 1));
        var list = await _service.ListPendingAsync(Maintainer, 0, 1000, Ct);

        (list.Page, list.PageSize, list.Total).ShouldBe((1, PrintProposalService.MaxPageSize, 1));
        return list.Pages.Single();
    }

    [Fact]
    public async Task List_ShouldShowTheCurrentAndTheSuggestedPage()
    {
        var item = await ReviewAsync(Proposal(20, At));

        item.Current.LineCount.ShouldBe(30);
        item.Proposed!.LineCount.ShouldBe(20);
        item.Problem.ShouldBeNull();
        item.Stale.ShouldBeFalse();
        item.AuthorDisplayName.ShouldBe("Author");
    }

    [Fact]
    public async Task List_ShouldNameWhyASuggestionNoLongerFits_AndMarkItStale()
    {
        var item = await ReviewAsync(Proposal(99, null));

        item.Proposed.ShouldBeNull();
        item.Problem!.Code.ShouldBe("lineCount");
        item.Stale.ShouldBeTrue();
    }

    [Fact]
    public async Task List_ShouldBeStale_WhenTheNextStartWasRecordedMeanwhile()
    {
        _repository.GetColumnsAsync(default, default).ReturnsForAnyArgs([new RecordedColumn(3, 1, 1_001_001, 12, "abc")]);

        (await ReviewAsync(Proposal(20, At, new PrintWordRequest { HebRefId = 1_001_001, Position = 14 }))).Stale.ShouldBeTrue();
        // a suggestion without a next start does not care
        (await ReviewAsync(Proposal(20, At))).Stale.ShouldBeFalse();
    }

    [Fact]
    public async Task List_ShouldNotBeStale_WhenOnlyTheSuggestedStartWasRecordedMeanwhile()
    {
        // accepting page 1 recorded where page 2 begins
        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs([new RecordedPage(2, null, At)]);
        _repository.GetColumnsAsync(default, default).ReturnsForAnyArgs([new RecordedColumn(2, 1, 1_001_001, 6, "abc")]);

        (await ReviewAsync(StartingAt(6))).Stale.ShouldBeFalse();
        (await ReviewAsync(StartingAt(7))).Stale.ShouldBeTrue();
        // made on a page that had data: any later change counts
        (await ReviewAsync(StartingAt(6) with { BaseUpdatedAt = At.AddDays(-1) })).Stale.ShouldBeTrue();

        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs([new RecordedPage(2, 30, At)]);
        (await ReviewAsync(StartingAt(6))).Stale.ShouldBeTrue();

        // a paragraph somebody added there would be lost; one on another page is none of its business
        _repository.GetPagesAsync(default, default).ReturnsForAnyArgs([new RecordedPage(2, null, At)]);
        _repository.GetBreaksAsync(default, default).ReturnsForAnyArgs([new RecordedBreak(1_001_001, 9, 0, "abc")]);
        (await ReviewAsync(StartingAt(6))).Stale.ShouldBeTrue();
        _repository.GetBreaksAsync(default, default).ReturnsForAnyArgs([new RecordedBreak(1_001_001, 3, 0, "abc")]);
        (await ReviewAsync(StartingAt(6))).Stale.ShouldBeFalse();
    }

    private static PrintPageProposal StartingAt(int position)
    {
        var content = new PrintPageContent { Columns = [new PrintPageColumnRequest { Column = 1, HebRefId = 1_001_001, Position = position }] };

        return Proposal(20, null) with { Desired = new PrintProposedPage(content, null) };
    }

    [Fact]
    public async Task Reject_WithATooLongReason_ShouldNotWrite()
    {
        var page = await _service.RejectAsync(1, 5, new string('a', 501), Ct);
        var edition = await _service.RejectEditionAsync(Maintainer, 1, new string('a', 501), Ct);

        page.Problem!.Code.ShouldBe("reason");
        edition.Problem!.Code.ShouldBe("reason");
        await _repository.DidNotReceiveWithAnyArgs().RejectProposalAsync(default, default, default, default);
        await _repository.DidNotReceiveWithAnyArgs().RejectLayoutAsync(default, default, default, default);
    }
}
