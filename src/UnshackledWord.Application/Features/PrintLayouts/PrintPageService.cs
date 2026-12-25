using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>
/// One page of a printed edition (roadmap 0040.10, 0040.11): read as the edition itself, saved by maintainers; a save by any other user
/// becomes a suggestion (0040.12).
/// </summary>
public sealed class PrintPageService
{
    private readonly IPrintLayoutRepository _repository;
    private readonly IPrintBibleTextReader _reader;
    private readonly PrintLayoutColumnsCache _cache;

    public PrintPageService(IPrintLayoutRepository repository, IPrintBibleTextReader reader, PrintLayoutColumnsCache cache)
    {
        _repository = repository;
        _reader = reader;
        _cache = cache;
    }

    public async Task<PrintPageOutcome> GetAsync(int id, int page, PrintLayoutCaller caller, CancellationToken token = default)
    {
        var layout = await _repository.GetAsync(id, token);
        if (layout is null || !caller.CanSee(layout)) return NotFound();
        if (!PrintPagePlanner.InRange(layout.Data, page))
        {
            return new PrintPageOutcome(PrintLayoutStatus.Invalid, Problem: PrintPagePlanner.PageOutOfRange(layout.Data, page));
        }

        return new PrintPageOutcome(PrintLayoutStatus.Ok, await DescribeWithPendingAsync(layout, page, caller, token));
    }

    public Task<PrintPageOutcome> SaveAsync(int id, int page, PrintLayoutCaller caller, DateTimeOffset? baseUpdatedAt, PrintPageContent content,
        CancellationToken token = default) =>
        caller.IsMaintainer
            ? WriteAsync(id, page, caller, baseUpdatedAt, (text, layout, recorded) => PrintPagePlanner.Save(text, layout, recorded, page, content), token)
            : ProposeAsync(id, page, caller, baseUpdatedAt, content, token);

    private async Task<PrintPageOutcome> ProposeAsync(int id, int page, PrintLayoutCaller caller, DateTimeOffset? baseUpdatedAt,
        PrintPageContent content, CancellationToken token)
    {
        var layout = await _repository.GetAsync(id, token);
        if (layout is null || !caller.CanSee(layout)) return NotFound();
        if (caller.UserId is not { } userId) return Forbidden("Only signed-in users may suggest a page.");

        var text = await _cache.GetTextAsync(_reader, token);
        // Without the request's route and time stamp: only what a suggestion stores.
        var desired = new PrintPageContent
        {
            Columns = content.Columns, Breaks = content.Breaks, LineCount = content.LineCount, NextPage = content.NextPage,
        };
        var write = await _repository.ProposePageAsync(id, page, userId, desired, (locked, recorded) =>
        {
            if (!caller.CanSee(locked)) return NotFoundPlan();
            if (locked.Data.State == PrintLayoutStates.Rejected)
            {
                return new PrintPagePlan(PrintLayoutStatus.Conflict, new PrintLayoutProblem
                {
                    Code = PrintLayoutErrorCodes.LayoutRejected,
                    Message = "The edition was rejected and takes no suggestions.",
                });
            }

            return IsOutdated(locked, recorded, page, baseUpdatedAt)
                ? StalePlan(text, locked, recorded, page)
                : PrintPagePlanner.Save(text, locked, recorded, page, desired);
        }, token);

        if (write.Refusal is { } refused) return new PrintPageOutcome(refused.Status, Problem: refused.Problem);
        if (write.Proposal is { } proposal)
        {
            return new PrintPageOutcome(PrintLayoutStatus.Ok, Proposal: PrintProposalService.ToResponse(proposal));
        }

        // Nothing differs: the pending suggestion, if any, is withdrawn.
        return new PrintPageOutcome(PrintLayoutStatus.Ok, await DescribeWithPendingAsync(layout, page, caller, token));
    }

    public Task<PrintPageOutcome> ClearAsync(int id, int page, PrintLayoutCaller caller, DateTimeOffset? baseUpdatedAt, CancellationToken token = default) =>
        WriteAsync(id, page, caller, baseUpdatedAt, (text, layout, recorded) => PrintPagePlanner.Clear(text, layout, recorded, page), token);

    private async Task<PrintPageOutcome> WriteAsync(int id, int page, PrintLayoutCaller caller, DateTimeOffset? baseUpdatedAt,
        Func<PrintBibleText, PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token)
    {
        // Access first: a caller who may not write learns nothing about their input.
        var layout = await _repository.GetAsync(id, token);
        if (layout is null || !caller.CanSee(layout)) return NotFound();
        if (!caller.IsMaintainer || caller.UserId is not { } userId) return Forbidden("Only maintainers may clear a page.");

        var text = await _cache.GetTextAsync(_reader, token);
        var write = await _repository.ApplyPageAsync(id, page, (locked, recorded) =>
                IsOutdated(locked, recorded, page, baseUpdatedAt) ? StalePlan(text, locked, recorded, page) : plan(text, locked, recorded),
            userId, PrintLayoutAuditSources.Edit, token);

        if (write.Refusal is { } refused) return new PrintPageOutcome(refused.Status, Problem: refused.Problem);
        if (write.Changed) _cache.Invalidate(id);

        layout = await _repository.GetAsync(id, token);

        return layout is null
            ? NotFound()
            : new PrintPageOutcome(PrintLayoutStatus.Ok, await DescribeWithPendingAsync(layout, page, caller, token), Changed: write.Changed);
    }

    private async Task<PrintPageResponse> DescribeWithPendingAsync(PrintLayout layout, int page, PrintLayoutCaller caller, CancellationToken token)
    {
        var response = await DescribeAsync(layout, page, token);
        if (caller.UserId is { } userId && await _repository.GetPendingProposalAsync(layout.Id, page, userId, token) is { } pending)
        {
            var recorded = new PrintRecorded(
                await _repository.GetColumnsAsync(layout.Id, token),
                await _repository.GetBreaksAsync(layout.Id, token),
                await _repository.GetPagesAsync(layout.Id, token));
            response.Pending = new PrintPagePendingResponse
            {
                Id = pending.Id,
                Content = pending.Desired.Content,
                CreatedAt = pending.CreatedAt,
                Stale = PrintPagePlanner.IsStale(pending, recorded),
            };
        }

        return response;
    }

    private static bool IsOutdated(PrintLayout layout, PrintRecorded recorded, int page, DateTimeOffset? baseUpdatedAt) =>
        PrintPagePlanner.InRange(layout.Data, page) && recorded.Pages.FirstOrDefault(p => p.Page == page)?.UpdatedAt != baseUpdatedAt;

    internal static PrintPagePlan StalePlan(PrintBibleText text, PrintLayout layout, PrintRecorded recorded, int page) =>
        new(PrintLayoutStatus.Conflict, Stale(PrintPagePlanner.Describe(text, layout, recorded, page)));

    private static PrintPagePlan NotFoundPlan() => new(PrintLayoutStatus.NotFound,
        new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotFound, Message = "The edition does not exist." });

    private static PrintPageOutcome Forbidden(string message) => new(PrintLayoutStatus.Forbidden,
        Problem: new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotAllowed, Message = message });

    private async Task<PrintPageResponse> DescribeAsync(PrintLayout layout, int page, CancellationToken token)
    {
        var text = await _cache.GetTextAsync(_reader, token);
        var recorded = new PrintRecorded(
            await _repository.GetColumnsAsync(layout.Id, token),
            await _repository.GetBreaksAsync(layout.Id, token),
            await _repository.GetPagesAsync(layout.Id, token));

        return PrintPagePlanner.Describe(text, layout, recorded, page);
    }

    private static PrintLayoutProblem Stale(PrintPageResponse current) => new()
    {
        Code = PrintLayoutErrorCodes.Stale,
        Message = "The page was changed in the meantime.",
        Current = current,
    };

    private static PrintPageOutcome NotFound() => new(PrintLayoutStatus.NotFound,
        Problem: new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotFound, Message = "The edition does not exist." });
}
