using UnshackledWord.Domain.Models.PrintLayouts;
using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

public sealed record PrintProposalOutcome(PrintLayoutStatus Status, AcceptPrintProposalResponse? Accepted = null,
    PrintPageProposalResponse? Proposal = null, PrintLayoutProblem? Problem = null);

/// <summary>
/// Review of page suggestions and proposed editions (roadmap 0040.12, the pattern of the TSK suggestions 0024.6) and the author's own list.
/// Creating a suggestion is a save of a page (<see cref="PrintPageService"/>). The endpoints let maintainers only reach the review methods.
/// </summary>
public sealed class PrintProposalService
{
    public const int MaxOwnItems = 200;
    public const int MaxEditions = 1000;
    public const int MaxPageSize = 200;

    private readonly IPrintLayoutRepository _repository;
    private readonly IPrintBibleTextReader _reader;
    private readonly PrintLayoutColumnsCache _cache;

    public PrintProposalService(IPrintLayoutRepository repository, IPrintBibleTextReader reader, PrintLayoutColumnsCache cache)
    {
        _repository = repository;
        _reader = reader;
        _cache = cache;
    }

    public static PrintPageProposalResponse ToResponse(PrintPageProposal proposal) => new()
    {
        Id = proposal.Id,
        PrintLayoutId = proposal.PrintLayoutId,
        PrintLayoutName = proposal.PrintLayoutName,
        Page = proposal.Page,
        State = proposal.State,
        Content = proposal.Desired.Content,
        CreatedAt = proposal.CreatedAt,
        DecidedAt = proposal.DecidedAt,
        Reason = proposal.Reason,
    };

    public async Task<MyPrintProposalsResponse> ListMineAsync(int userId, CancellationToken token = default) => new()
    {
        Proposals = (await _repository.GetProposalsOfUserAsync(userId, MaxOwnItems, token)).Select(ToResponse).ToList(),
    };

    public async Task<PrintProposalReviewListResponse> ListPendingAsync(PrintLayoutCaller maintainer, int page, int pageSize,
        CancellationToken token = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var editions = await _repository.GetProposedLayoutsAsync(MaxEditions, token);
        var (proposals, total) = await _repository.GetPendingProposalsAsync(page, pageSize, token);
        var items = new List<PrintPageReviewItemResponse>(proposals.Count);
        if (proposals.Count > 0)
        {
            var text = await _cache.GetTextAsync(_reader, token);
            foreach (var group in proposals.GroupBy(p => p.PrintLayoutId))
            {
                if (await _repository.GetAsync(group.Key, token) is not { } layout) continue;

                var recorded = new PrintRecorded(
                    await _repository.GetColumnsAsync(layout.Id, token),
                    await _repository.GetBreaksAsync(layout.Id, token),
                    await _repository.GetPagesAsync(layout.Id, token));
                items.AddRange(group.Select(p => ToReviewItem(text, layout, recorded, p)));
            }
        }

        return new PrintProposalReviewListResponse
        {
            Editions = editions.Select(e => new PrintEditionReviewItemResponse
            {
                PrintLayout = PrintLayoutService.ToResponse(e.Layout, maintainer),
                AuthorUserId = e.Layout.CreatedByUserId,
                AuthorDisplayName = e.AuthorDisplayName,
            }).ToList(),
            Pages = items,
            Total = total,
            Page = page,
            PageSize = pageSize,
        };
    }

    public async Task<PrintProposalOutcome> AcceptAsync(int maintainerId, int proposalId, bool force, CancellationToken token = default)
    {
        var text = await _cache.GetTextAsync(_reader, token);
        var decision = await _repository.AcceptProposalAsync(proposalId, maintainerId, (proposal, layout, recorded) =>
            !force && PrintPagePlanner.InRange(layout.Data, proposal.Page) && PrintPagePlanner.IsStale(proposal, recorded)
                ? PrintPageService.StalePlan(text, layout, recorded, proposal.Page)
                : PrintPagePlanner.Save(text, layout, recorded, proposal.Page, proposal.Desired.Content), token);

        if (decision.Refusal is { } refused) return new PrintProposalOutcome(refused.Status, Problem: refused.Problem);

        var accepted = decision.Proposal!;
        if (decision.Changed) _cache.Invalidate(accepted.PrintLayoutId);

        var current = (await _repository.GetAsync(accepted.PrintLayoutId, token))!;
        var after = new PrintRecorded(
            await _repository.GetColumnsAsync(current.Id, token),
            await _repository.GetBreaksAsync(current.Id, token),
            await _repository.GetPagesAsync(current.Id, token));

        return new PrintProposalOutcome(PrintLayoutStatus.Ok, new AcceptPrintProposalResponse
        {
            Proposal = ToResponse(accepted),
            Page = PrintPagePlanner.Describe(text, current, after, accepted.Page),
        });
    }

    public async Task<PrintProposalOutcome> RejectAsync(int maintainerId, int proposalId, string? reason, CancellationToken token = default)
    {
        var (clean, problem) = CleanReason(reason);
        if (problem is not null) return new PrintProposalOutcome(PrintLayoutStatus.Invalid, Problem: problem);

        var decision = await _repository.RejectProposalAsync(proposalId, maintainerId, clean, token);

        return decision.Refusal is { } refused
            ? new PrintProposalOutcome(refused.Status, Problem: refused.Problem)
            : new PrintProposalOutcome(PrintLayoutStatus.Ok, Proposal: ToResponse(decision.Proposal!));
    }

    public async Task<PrintLayoutOutcome> AcceptEditionAsync(PrintLayoutCaller maintainer, int id, CancellationToken token = default) =>
        ToOutcome(await _repository.AcceptLayoutAsync(id, maintainer.UserId!.Value, token), maintainer);

    public async Task<PrintLayoutOutcome> RejectEditionAsync(PrintLayoutCaller maintainer, int id, string? reason, CancellationToken token = default)
    {
        var (clean, problem) = CleanReason(reason);

        return problem is not null
            ? new PrintLayoutOutcome(PrintLayoutStatus.Invalid, Problem: problem)
            : ToOutcome(await _repository.RejectLayoutAsync(id, maintainer.UserId!.Value, clean, token), maintainer);
    }

    private PrintLayoutOutcome ToOutcome(PrintEditionDecision decision, PrintLayoutCaller caller)
    {
        if (decision.Refusal is { } refused) return new PrintLayoutOutcome(decision.Status, Problem: refused);

        _cache.Invalidate(decision.Layout!.Id);

        return new PrintLayoutOutcome(PrintLayoutStatus.Ok, PrintLayoutService.ToResponse(decision.Layout, caller));
    }

    private static (string? Reason, PrintLayoutProblem? Problem) CleanReason(string? reason)
    {
        var clean = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        return clean?.Length > PrintLayoutRules.MaxReasonLength
            ? (null, new PrintLayoutProblem
            {
                Code = PrintLayoutErrorCodes.Reason,
                Message = $"The reason must have at most {PrintLayoutRules.MaxReasonLength} characters.",
            })
            : (clean, null);
    }

    private static PrintPageReviewItemResponse ToReviewItem(PrintBibleText text, PrintLayout layout, PrintRecorded recorded, PrintPageProposal proposal)
    {
        var plan = PrintPagePlanner.Save(text, layout, recorded, proposal.Page, proposal.Desired.Content);

        return new PrintPageReviewItemResponse
        {
            Id = proposal.Id,
            PrintLayoutId = layout.Id,
            PrintLayoutName = layout.Data.Name,
            PrintLayoutState = layout.Data.State,
            Page = proposal.Page,
            Current = PrintPagePlanner.Describe(text, layout, recorded, proposal.Page),
            Proposed = plan.Status == PrintLayoutStatus.Ok
                ? PrintPagePlanner.Describe(text, layout, PrintPagePlanner.Apply(recorded, proposal.Page, plan), proposal.Page)
                : null,
            Problem = plan.Problem,
            Content = proposal.Desired.Content,
            AuthorUserId = proposal.UserId,
            AuthorDisplayName = proposal.AuthorDisplayName,
            CreatedAt = proposal.CreatedAt,
            BaseUpdatedAt = proposal.BaseUpdatedAt,
            Stale = PrintPagePlanner.IsStale(proposal, recorded),
        };
    }
}
