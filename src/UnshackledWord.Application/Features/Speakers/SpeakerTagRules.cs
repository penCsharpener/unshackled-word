using System.Security.Cryptography;
using System.Text;
using UnshackledWord.Application.Features.Seed.Anchoring;

namespace UnshackledWord.Application.Features.Speakers;

/// <summary>An own tag as it is stored; <see cref="SpeakerId"/> null = the narrator.</summary>
public sealed record SpeakerTagValue(int? SpeakerId, string WordHash, string Source);

/// <summary>What happens to the confirmed tag of one STEP word; <see cref="After"/> null = the tag is removed.</summary>
public sealed record SpeakerTagChange(int StepWordId, int LxxRefId, int Position, short Occurrence, SpeakerTagValue? Before, SpeakerTagValue? After);

/// <summary>The write rules of own tags (roadmap 0041.6), pure. Only words whose tag changes are returned.</summary>
public static class SpeakerTagRules
{
    public const string HumanSource = "human";
    public const string AiSource = "ai";

    /// <summary>
    /// Sets a speaker (null = narrator). A word whose source already says so needs no tag, so an existing one is removed; where the source names
    /// alternatives or leaves the speaker open, the tag is stored and settles the question.
    /// </summary>
    public static List<SpeakerTagChange> Set(IEnumerable<SpeakerStepValueRow> words, int? speakerId, string source = HumanSource) =>
        words.Select(word =>
            {
                var sourceSaysSo = word.Origin is null
                    ? speakerId is null
                    : word.Origin != SpeakerOrigins.Open && word.SpeakerId == speakerId && (word.AltSpeakerIds?.Length ?? 0) == 0;
                return Change(word, sourceSaysSo ? null : new SpeakerTagValue(speakerId, SourceKey.Hash(word.Text), source));
            })
            .Where(c => c.Before != c.After)
            .ToList();

    /// <summary>Removes the own tags: the source shows again.</summary>
    public static List<SpeakerTagChange> Reset(IEnumerable<SpeakerStepValueRow> words) =>
        words.Where(w => w.HasTag).Select(w => Change(w, null)).ToList();

    /// <summary>Version of the confirmed tags of the given words; null while none has a tag.</summary>
    public static string? Version(IEnumerable<SpeakerStepValueRow> words)
    {
        var lines = words.Where(w => w.HasTag)
            .Select(w => FormattableString.Invariant($"{w.LxxRefId}:{w.Position}:{w.Occurrence}:{w.TagSpeakerId}:{w.TagWordHash}"))
            .Order(StringComparer.Ordinal)
            .ToList();
        return lines.Count == 0 ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))))[..16];
    }

    private static SpeakerTagChange Change(SpeakerStepValueRow word, SpeakerTagValue? after) => new(word.StepWordId, word.LxxRefId, word.Position, word.Occurrence,
        word.HasTag ? new SpeakerTagValue(word.TagSpeakerId, word.TagWordHash ?? string.Empty, word.TagSource ?? HumanSource) : null, after);
}
