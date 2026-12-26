namespace UnshackledWord.Application.Features.Speakers;

/// <summary>Where a write of tags belongs, for the lock and the audit; no user for a seed import.</summary>
public sealed record SpeakerTagWrite(bool Hebrew, int BibleBookId, int Chapter, int? UserId, string Action, int? AgentRunId = null);

/// <summary>Writes of own speaker tags and speakers (roadmap 0041.6). Every write is audited in its transaction.</summary>
public interface ISpeakerTagRepository
{
    /// <summary>
    /// Under a lock of the chapter: reads the values of the words, lets <paramref name="plan"/> decide the changes (null = write nothing) and applies them.
    /// </summary>
    Task ApplyAsync(SpeakerTagWrite write, IReadOnlyCollection<int> stepWordIds, Func<IReadOnlyList<SpeakerStepValueRow>, IReadOnlyList<SpeakerTagChange>?> plan,
        CancellationToken token = default);

    Task<bool> SpeakerExistsAsync(int speakerId, CancellationToken token = default);

    Task<IReadOnlyList<SpeakerRow>> SearchAsync(string? query, int limit, CancellationToken token = default);

    /// <summary>
    /// Creates a speaker with a new key and the next free colour rank. Null when a speaker has both names already; throws
    /// <see cref="SpeakersNotImportedException"/> before the speaker list was imported.
    /// </summary>
    Task<SpeakerRow?> CreateAsync(string nameDe, string nameEn, int userId, CancellationToken token = default);
}

/// <summary>A speaker created before the setup step <c>speakers</c> would take a rank of the list.</summary>
public sealed class SpeakersNotImportedException : Exception;
