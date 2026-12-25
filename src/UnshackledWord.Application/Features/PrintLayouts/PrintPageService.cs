using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>
/// One page of a printed edition (roadmap 0040.10, 0040.11): read as the edition itself, written by maintainers only (suggestions of other
/// users are 0040.12).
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

        return new PrintPageOutcome(PrintLayoutStatus.Ok, await DescribeAsync(layout, page, token));
    }

    public Task<PrintPageOutcome> SaveAsync(int id, int page, PrintLayoutCaller caller, DateTimeOffset? baseUpdatedAt, PrintPageContent content,
        CancellationToken token = default) =>
        WriteAsync(id, page, caller, baseUpdatedAt, (text, layout, recorded) => PrintPagePlanner.Save(text, layout, recorded, page, content), token);

    public Task<PrintPageOutcome> ClearAsync(int id, int page, PrintLayoutCaller caller, DateTimeOffset? baseUpdatedAt, CancellationToken token = default) =>
        WriteAsync(id, page, caller, baseUpdatedAt, (text, layout, recorded) => PrintPagePlanner.Clear(text, layout, recorded, page), token);

    private async Task<PrintPageOutcome> WriteAsync(int id, int page, PrintLayoutCaller caller, DateTimeOffset? baseUpdatedAt,
        Func<PrintBibleText, PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token)
    {
        // Access first: a caller who may not write learns nothing about their input.
        var layout = await _repository.GetAsync(id, token);
        if (layout is null || !caller.CanSee(layout)) return NotFound();
        if (!caller.IsMaintainer || caller.UserId is not { } userId)
        {
            return new PrintPageOutcome(PrintLayoutStatus.Forbidden,
                Problem: new PrintLayoutProblem { Code = PrintLayoutErrorCodes.NotAllowed, Message = "Only maintainers may save a page." });
        }

        var text = await _cache.GetTextAsync(_reader, token);
        var write = await _repository.ApplyPageAsync(id, page, (locked, recorded) =>
                PrintPagePlanner.InRange(locked.Data, page) && recorded.Pages.FirstOrDefault(p => p.Page == page)?.UpdatedAt != baseUpdatedAt
                    ? new PrintPagePlan(PrintLayoutStatus.Conflict,
                        Stale(PrintPagePlanner.Describe(text, locked, recorded, page)))
                    : plan(text, locked, recorded),
            userId, PrintLayoutAuditSources.Edit, token);

        if (write.Refusal is { } refused) return new PrintPageOutcome(refused.Status, Problem: refused.Problem);
        if (write.Changed) _cache.Invalidate(id);

        layout = await _repository.GetAsync(id, token);

        return layout is null
            ? NotFound()
            : new PrintPageOutcome(PrintLayoutStatus.Ok, await DescribeAsync(layout, page, token), Changed: write.Changed);
    }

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
