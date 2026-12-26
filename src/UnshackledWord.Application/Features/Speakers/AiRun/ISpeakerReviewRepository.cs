namespace UnshackledWord.Application.Features.Speakers.AiRun;

public static class SpeakerRunItemStates
{
    public const string Pending = "pending";
    public const string Accepted = "accepted";
    public const string Changed = "changed";
    public const string Rejected = "rejected";
}

/// <summary>A row of <c>SpeakerRunItems</c> with the model of its run and the name of who decided.</summary>
public sealed record SpeakerRunItemRecord(
    int Id,
    int? AgentRunId,
    string? Model,
    int BibleBookId,
    int Chapter,
    string Kind,
    int? SpeakerId,
    string? Name,
    string? Confidence,
    string? Reason,
    IReadOnlyList<SpeakerProposalWord> Words,
    string BaseHash,
    string? State,
    int? FinalSpeakerId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt,
    string? DecidedByDisplayName);

/// <param name="State"><c>pending</c>, <c>decided</c> or <c>unknown</c> (no answer and no confirmed tag yet).</param>
public sealed record SpeakerRunItemFilter(string State, int? BibleBookId, int? RunId, string? Confidence);

/// <summary>The new state of an item; <see cref="FinalSpeakerId"/> only for <c>changed</c> (null = narrator).</summary>
public sealed record SpeakerRunItemDecision(string State, int? FinalSpeakerId);

/// <summary>The review of <c>SpeakerRunItems</c> (roadmap 0041.8c).</summary>
public interface ISpeakerReviewRepository
{
    Task<SpeakerRunItemRecord?> GetAsync(int id, CancellationToken token = default);

    Task<(IReadOnlyList<SpeakerRunItemRecord> Items, int Total)> ListAsync(SpeakerRunItemFilter filter, int offset, int limit,
        CancellationToken token = default);

    Task<int> CountPendingAsync(CancellationToken token = default);

    /// <summary>
    /// In one transaction under the chapter lock: checks that the item is pending, for <c>accepted</c> and <c>changed</c> lets <paramref name="plan"/>
    /// decide the tag changes from the values of the words (null = stale, nothing is written) and writes them with their audit row, removes the proposed
    /// rows of the item and marks it.
    /// </summary>
    Task<SpeakerDecisionStatus> DecideAsync(int id, int maintainerId, SpeakerRunItemDecision decision, IReadOnlyCollection<int> stepWordIds,
        Func<SpeakerRunItemRecord, IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default);
}
