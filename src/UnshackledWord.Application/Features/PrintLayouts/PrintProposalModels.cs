using UnshackledWord.Domain.WebApi.PrintLayouts;

namespace UnshackledWord.Application.Features.PrintLayouts;

/// <summary>
/// <c>PrintLayoutProposals.Desired</c>. <see cref="BaseNextPage"/> is the recorded start of the next page when the suggestion was made, so that
/// a suggestion setting that start turns stale when somebody records it in between.
/// </summary>
public sealed record PrintProposedPage(PrintPageContent Content, PrintWordRequest? BaseNextPage);

/// <summary>One <c>PrintLayoutProposals</c> row (roadmap 0040.12) with the edition's and the author's names.</summary>
public sealed record PrintPageProposal(
    int Id,
    int PrintLayoutId,
    int Page,
    PrintProposedPage Desired,
    DateTimeOffset? BaseUpdatedAt,
    int UserId,
    DateTimeOffset CreatedAt,
    string State,
    DateTimeOffset? DecidedAt,
    string? Reason,
    string PrintLayoutName,
    string PrintLayoutState,
    string AuthorDisplayName);

/// <summary>A refusal, the new suggestion, or neither if nothing differs (then the pending one is withdrawn).</summary>
public sealed record PrintProposalWrite(PrintPagePlan? Refusal = null, PrintPageProposal? Proposal = null);

/// <summary>Result of accepting or rejecting a page suggestion; <see cref="Refusal"/> is null if it was decided.</summary>
public sealed record PrintProposalDecision(PrintPagePlan? Refusal = null, PrintPageProposal? Proposal = null, bool Changed = false);

/// <summary>A proposed edition with its author's name.</summary>
public sealed record PrintEditionProposal(PrintLayout Layout, string? AuthorDisplayName);

/// <summary>A decision on a proposed edition; <see cref="Refusal"/> is null if it was taken.</summary>
public sealed record PrintEditionDecision(PrintLayoutProblem? Refusal = null, PrintLayoutStatus Status = PrintLayoutStatus.Ok, PrintLayout? Layout = null);

/// <summary>Suggestions and their review (table <c>PrintLayoutProposals</c>, proposed editions). Every write is one transaction.</summary>
public partial interface IPrintLayoutRepository
{
    /// <summary>
    /// With the edition locked: runs <paramref name="plan"/>, supersedes the user's pending suggestion of the page and, if the plan changes
    /// something, stores <paramref name="content"/>. Refused with <c>tooManyProposals</c> over the limit.
    /// </summary>
    Task<PrintProposalWrite> ProposePageAsync(int id, int page, int userId, PrintPageContent content,
        Func<PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token = default);

    Task<PrintPageProposal?> GetPendingProposalAsync(int id, int page, int userId, CancellationToken token = default);

    /// <summary>The user's suggestions, newest first, all states.</summary>
    Task<IReadOnlyList<PrintPageProposal>> GetProposalsOfUserAsync(int userId, int limit, CancellationToken token = default);

    /// <summary>Pending suggestions by edition, page and creation time, and their number over all list pages.</summary>
    Task<(IReadOnlyList<PrintPageProposal> Items, int Total)> GetPendingProposalsAsync(int page, int pageSize, CancellationToken token = default);

    /// <summary>The editions in state <c>proposed</c>, oldest first.</summary>
    Task<IReadOnlyList<PrintEditionProposal>> GetProposedLayoutsAsync(int limit, CancellationToken token = default);

    /// <summary>
    /// Applies a pending suggestion of an active edition through the page write path (audit <c>Source</c> <c>proposal</c>), marks it accepted
    /// and writes the admin log. <paramref name="plan"/> validates it against what is recorded now.
    /// </summary>
    Task<PrintProposalDecision> AcceptProposalAsync(int proposalId, int maintainerId,
        Func<PrintPageProposal, PrintLayout, PrintRecorded, PrintPagePlan> plan, CancellationToken token = default);

    Task<PrintProposalDecision> RejectProposalAsync(int proposalId, int maintainerId, string? reason, CancellationToken token = default);

    /// <summary>Makes a proposed edition active.</summary>
    Task<PrintEditionDecision> AcceptLayoutAsync(int id, int maintainerId, CancellationToken token = default);

    /// <summary>Rejects a proposed edition: its ISBNs no longer block others and its pending page suggestions are rejected with it.</summary>
    Task<PrintEditionDecision> RejectLayoutAsync(int id, int maintainerId, string? reason, CancellationToken token = default);
}
