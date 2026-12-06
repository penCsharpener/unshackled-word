using UnshackledWord.Application.Features.Composition;
using UnshackledWord.Domain.Models.Dbo.StrongsGerman;

namespace UnshackledWord.Application.Features.StrongsGerman;

/// <summary>A proposed German text (usually from a translation run) for <see cref="IStrongsGermanTextRepository.UpsertProposalAsync"/>.</summary>
public sealed record StrongsGermanTextProposal(
    string Key,
    string Kind,
    string Text,
    string Source,
    string? SourceHash,
    string? Model = null,
    int? AgentRunId = null,
    int? UserId = null);

/// <summary>
/// Access to <c>StrongsGermanTexts</c> (roadmap 0036, migration 0064): German texts of Strong's entries by key and kind, at most one approved and one proposed row each.
/// Also reads the English dictionary row the dictionary kinds translate.
/// </summary>
public interface IStrongsGermanTextRepository
{
    /// <summary>Every row (both statuses, all kinds) of the given keys.</summary>
    Task<IReadOnlyList<StrongsGermanTextDbo>> GetByKeysAsync(IReadOnlyCollection<string> keys, CancellationToken token = default);

    /// <summary>The Open Scriptures dictionary row of a base number (G1521, H1254), or null.</summary>
    Task<StrongsDictionaryEntry?> GetDictionaryEntryAsync(string key, CancellationToken token = default);

    /// <summary>Inserts or replaces the proposed row of the key and kind; an approved row is never touched.</summary>
    Task UpsertProposalAsync(StrongsGermanTextProposal proposal, CancellationToken token = default);

    /// <summary>Moves the proposal to approved in one transaction, replacing an approved row (UserId = approver). False when there is no proposal.</summary>
    Task<bool> ApproveAsync(string key, string kind, int userId, CancellationToken token = default);

    /// <summary>Saves a maintainer's text as approved (Source <c>human</c>), replacing the approved row and discarding the proposal of the key and kind.</summary>
    Task SaveHumanAsync(string key, string kind, string text, string? sourceHash, int userId, CancellationToken token = default);

    /// <summary>Deletes the proposal of the key and kind; false when there was none.</summary>
    Task<bool> DeleteProposalAsync(string key, string kind, CancellationToken token = default);
}
