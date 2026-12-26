using System.Security.Cryptography;
using System.Text;
using UnshackledWord.Application.Features.Seed.Anchoring;
using UnshackledWord.Application.Repositories;
using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Features.Speakers;

/// <summary>The range and stale rules of suggestions (roadmap 0041.7), pure.</summary>
public static class SpeakerProposalRules
{
    /// <summary>
    /// Fingerprint of the words of a range in text order: address, word, source value and own tag. Another STEP word, a re-imported source value or a
    /// changed tag in the range changes it; changes elsewhere in the chapter do not.
    /// </summary>
    public static string BaseHash(IEnumerable<SpeakerStepValueRow> range)
    {
        var lines = range.Select(w => FormattableString.Invariant(
            $"{w.LxxRefId}:{w.Position}:{w.Occurrence}:{SourceKey.Hash(w.Text)}:{w.Origin}:{w.SpeakerId}:{string.Join(',', w.AltSpeakerIds ?? [])}:{w.HasTag}:{w.TagSpeakerId}:{w.TagWordHash}"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }

    public static SpeakerWordRef Ref(SpeakerStepValueRow word) => new(word.LxxRefId, word.Position, word.Occurrence);

    /// <summary>The values of the originals from <paramref name="first"/> to <paramref name="end"/>, in text order.</summary>
    public static List<SpeakerStepValueRow> Range(IReadOnlyList<ChapterOriginalWordRow> originals, IReadOnlyList<SpeakerStepValueRow> words, int first, int end)
    {
        var byId = words.ToDictionary(w => w.StepWordId);
        return originals.Skip(first).Take(end - first + 1).Where(o => byId.ContainsKey(o.Id)).Select(o => byId[o.Id]).ToList();
    }

    /// <summary>The words from <paramref name="first"/> to <paramref name="last"/>; empty when an end is gone.</summary>
    public static List<SpeakerStepValueRow> Range(IReadOnlyList<ChapterOriginalWordRow> originals, IReadOnlyList<SpeakerStepValueRow> words,
        SpeakerWordRef first, SpeakerWordRef last)
    {
        var all = Range(originals, words, 0, originals.Count - 1);
        var from = all.FindIndex(w => Ref(w) == first);
        var to = all.FindIndex(w => Ref(w) == last);
        return from < 0 || to < from ? [] : all.GetRange(from, to - from + 1);
    }

    /// <summary>Speakers of the range before and after the changes, with the address of each word as the client knows it.</summary>
    public static List<SpeakerProposalWord> Snapshot(IReadOnlyList<ChapterOriginalWordRow> originals, IReadOnlyList<SpeakerStepValueRow> range,
        IReadOnlyList<SpeakerTagChange> changes)
    {
        var after = changes.ToDictionary(c => c.StepWordId, c => c.After);
        var addresses = originals.GroupBy(o => (o.HebRefId, o.Position))
            .SelectMany(g => g.Select((o, occurrence) => (o.Id, Verse: o.HebRefId % 1000, Occurrence: occurrence)))
            .ToDictionary(a => a.Id);
        return range.Select(w => new SpeakerProposalWord(w.LxxRefId, w.Position, w.Occurrence, addresses[w.StepWordId].Verse,
                addresses[w.StepWordId].Occurrence, SpeakerChapterReadService.ValueOf(w), SpeakerChapterReadService.ValueOf(w, after)))
            .ToList();
    }
}
