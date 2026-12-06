using UnshackledWord.Application.Features.Composition.Agent;

namespace UnshackledWord.Application.Features.Composition.Review;

/// <summary>A lexicon row as the review needs it (key, language, spelling, gloss).</summary>
public sealed record CompositionLexiconRow(string Key, int LanguageId, string Word, string? Transliteration, string? Gloss);

/// <summary>What a confirm in the database did.</summary>
public enum CompositionMoveStatus
{
    /// <summary>The proposed set (check and links) replaced the confirmed one.</summary>
    Confirmed,

    /// <summary>The key has no proposed check row.</summary>
    NoProposal,

    /// <summary>The confirmed set is <c>human</c> and the caller did not ask to replace it.</summary>
    HumanProtected,
}

/// <summary>A page of proposed keys with the total.</summary>
public sealed record CompositionProposalPage(int Total, IReadOnlyList<string> Keys);

/// <summary>Reads and writes of the composition review and the human editor (roadmap 0034.13). Every write is one transaction over the key's links and checks.</summary>
public interface ICompositionReviewRepository
{
    Task<IReadOnlyList<CompositionLexiconRow>> GetLexiconAsync(IReadOnlyCollection<string> keys, CancellationToken token = default);

    /// <summary>The confirmed component edges reachable from <paramref name="from"/> (parent to its components, transitively), for the cycle check.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetConfirmedGraphAsync(IReadOnlyCollection<string> from, CancellationToken token = default);

    Task<IReadOnlyList<StrongsCompositionEntry>> GetEntriesAsync(IReadOnlyCollection<string> keys, CancellationToken token = default);

    /// <summary>Entries with a proposed check row, filtered by lexicon language and run, paged by key.</summary>
    Task<CompositionProposalPage> ListProposedKeysAsync(int? languageId, int? runId, int skip, int take, CancellationToken token = default);

    /// <summary>Every proposed key of a run (for the bulk confirm).</summary>
    Task<IReadOnlyList<string>> GetProposedKeysOfRunAsync(int runId, CancellationToken token = default);

    /// <summary>Replaces both sets of the key by the confirmed <c>human</c> set of the plan (a proposal is discarded), with the user and the time.</summary>
    Task SaveHumanAsync(string key, CompositionPlan plan, int userId, CancellationToken token = default);

    /// <summary>Moves the proposed set over the confirmed one (check and links, source and run id kept, user = reviewer).</summary>
    Task<CompositionMoveStatus> ConfirmAsync(string key, int userId, bool replaceHuman, CancellationToken token = default);

    /// <summary>Deletes the proposed links and the proposed check row only; false when there was no proposal.</summary>
    Task<bool> RejectAsync(string key, CancellationToken token = default);
}
