using UnshackledWord.Domain.WebApi.Speakers;

namespace UnshackledWord.Application.Features.Speakers;

/// <summary>The stable address of one STEP word, as in <c>SpeakerWordTags</c>.</summary>
public readonly record struct SpeakerWordRef(int LxxRefId, int Position, short Occurrence);

/// <summary>One word of a suggested range as at the time of the suggestion (<c>SpeakerTagProposals.Words</c>); Before/After null = narrator.</summary>
public sealed record SpeakerProposalWord(int LxxRefId, int Position, short Occurrence, int Verse, int AddressOccurrence, SpeakerValue? Before,
    SpeakerValue? After);

/// <summary>A row of <c>SpeakerTagProposals</c>.</summary>
public sealed record SpeakerProposalRecord(
    int Id,
    int BibleBookId,
    int Chapter,
    SpeakerWordRef First,
    SpeakerWordRef Last,
    bool Reset,
    int? SpeakerId,
    string BaseHash,
    IReadOnlyList<SpeakerProposalWord> Words,
    int UserId,
    DateTimeOffset CreatedAt,
    string State,
    DateTimeOffset? DecidedAt,
    string? Reason,
    string AuthorDisplayName = "",
    string? DecidedByDisplayName = null);

/// <summary>Who suggests something for which range.</summary>
public sealed record SpeakerProposalTarget(int UserId, int BibleBookId, int Chapter, SpeakerWordRef First, SpeakerWordRef Last);

public sealed record SpeakerProposalDraft(bool Reset, int? SpeakerId, string BaseHash, IReadOnlyList<SpeakerProposalWord> Words);

/// <summary>
/// What a suggestion amounts to under the chapter lock: <see cref="Draft"/> set = store it; else, unless <see cref="Stale"/>, nothing would change and a
/// pending suggestion of the same range is withdrawn.
/// </summary>
public sealed record SpeakerProposalPlan(bool Stale, SpeakerProposalDraft? Draft);

public enum SpeakerDecisionStatus
{
    Ok,
    NotFound,
    NotPending,
    Stale,
}

public sealed record SpeakerProposalDecision(SpeakerDecisionStatus Status, SpeakerProposalRecord? Proposal = null);

/// <summary>Table <c>SpeakerTagProposals</c> (migration 0084).</summary>
public interface ISpeakerProposalRepository
{
    Task<SpeakerProposalRecord?> GetAsync(int id, CancellationToken token = default);

    /// <summary>
    /// In one transaction under the chapter lock: reads the values of the words and lets <paramref name="plan"/> decide. A draft supersedes the user's
    /// pending suggestion of the range and is stored; no draft (and not stale) only supersedes. Returns the new or the withdrawn suggestion, else null.
    /// </summary>
    Task<SpeakerProposalRecord?> ProposeAsync(SpeakerProposalTarget target, IReadOnlyCollection<int> stepWordIds,
        Func<IReadOnlyList<SpeakerStepValueRow>, SpeakerProposalPlan> plan, CancellationToken token = default);

    /// <summary>
    /// In one transaction under the chapter lock: checks that the suggestion is pending, lets <paramref name="plan"/> decide the changes (null = stale,
    /// nothing is written), writes them with their audit row as a direct write does and marks the suggestion accepted.
    /// </summary>
    Task<SpeakerProposalDecision> AcceptAsync(int id, int maintainerId, IReadOnlyCollection<int> stepWordIds,
        Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan, CancellationToken token = default);

    Task<SpeakerProposalDecision> RejectAsync(int id, int maintainerId, string reason, CancellationToken token = default);

    /// <summary>The user's suggestions, newest first, optionally of one chapter.</summary>
    Task<IReadOnlyList<SpeakerProposalRecord>> GetOfUserAsync(int userId, int? bibleBookId, int? chapter, int limit, CancellationToken token = default);

    /// <summary>Without superseded ones: pending first in Bible order, then the decided ones, newest first.</summary>
    Task<(IReadOnlyList<SpeakerProposalRecord> Items, int Total, int Pending)> ListAsync(int offset, int limit, CancellationToken token = default);
}

/// <summary>A word of an open passage; chapter and verse in Elberfelder counting.</summary>
public sealed class OpenSpeakerWordRow
{
    public int BibleBookId { get; set; }
    public int HebRefId { get; set; }
    public int[]? AltSpeakerIds { get; set; }
}

/// <summary>A confirmed tag with the STEP word at its address (<see cref="Text"/> null = none).</summary>
public sealed class SpeakerTagCheckRow
{
    public int HebRefId { get; set; }
    public int Position { get; set; }
    public int Occurrence { get; set; }
    public int? SpeakerId { get; set; }
    public string WordHash { get; set; } = string.Empty;
    public string? Text { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Reads of the review page "Offen" (roadmap 0041.7).</summary>
public interface ISpeakerOpenRepository
{
    /// <summary>Words without speaker in the source and without confirmed tag, in Bible order.</summary>
    Task<IReadOnlyList<OpenSpeakerWordRow>> GetOpenWordsAsync(int? bibleBookId, CancellationToken token = default);

    Task<IReadOnlyList<SpeakerTagCheckRow>> GetTagsAsync(int? bibleBookId, CancellationToken token = default);

    Task<IReadOnlyList<SpeakerImportBookResponse>> GetReportAsync(CancellationToken token = default);
}
