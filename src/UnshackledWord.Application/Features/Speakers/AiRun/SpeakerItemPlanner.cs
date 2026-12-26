using UnshackledWord.Domain.Models.Study;

namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>A row of <c>SpeakerRunItems</c> to store, with the changes that become proposed tags (none for <c>unknown</c> and <c>invalid</c>).</summary>
public sealed record SpeakerItemDraft(SpeakerAnswerItem Answer, int FirstVerse, IReadOnlyList<SpeakerProposalWord> Words, string BaseHash,
    IReadOnlyList<SpeakerTagChange> Changes)
{
    public bool Proposal => Answer.Kind is SpeakerItemKinds.Speaker or SpeakerItemKinds.Narrator;
}

public sealed record SpeakerItemPlan(IReadOnlyList<SpeakerItemDraft> Items, SpeakerPassageResult Result);

/// <summary>What an answer of one task amounts to under the chapter lock (roadmap 0041.8b, 05b-ai-review.md "Storing an answer"), pure.</summary>
public static class SpeakerItemPlanner
{
    /// <param name="fresh">The values of the words of the task, read again in the transaction that stores.</param>
    /// <param name="originals">The original words of the verses of the passage.</param>
    public static SpeakerItemPlan Plan(SpeakerPackageTask task, IReadOnlyList<SpeakerAnswerItem> answers, IReadOnlyList<SpeakerStepValueRow> fresh,
        IReadOnlyList<ChapterOriginalWordRow> originals)
    {
        var now = fresh.ToDictionary(w => w.StepWordId);
        var verses = originals.DistinctBy(o => o.Id).ToList();
        var drafts = new List<SpeakerItemDraft>();
        int same = 0, overtaken = 0;

        foreach (var answer in answers)
        {
            // what a person confirmed during the call wins, and a word that changed meanwhile was not the one asked
            var words = task.Words.Skip(answer.From - 1).Take(answer.To - answer.From + 1)
                .Where(w => now.TryGetValue(w.Value.StepWordId, out var value) && !value.HasTag && Unchanged(w.Value, value))
                .Select(w => now[w.Value.StepWordId])
                .DistinctBy(w => w.StepWordId)
                .ToList();

            if (words.Count == 0)
            {
                overtaken++;
                continue;
            }

            var proposal = answer.Kind is SpeakerItemKinds.Speaker or SpeakerItemKinds.Narrator;
            var changes = proposal ? SpeakerTagRules.Set(words, answer.SpeakerId) : [];

            if (proposal && changes.Count == 0)
            {
                same += words.Count;
                continue;
            }

            var snapshot = SpeakerProposalRules.Snapshot(verses, words, changes);
            drafts.Add(new SpeakerItemDraft(answer, snapshot[0].Verse, snapshot, SpeakerProposalRules.BaseHash(words), changes));
        }

        return new SpeakerItemPlan(drafts, new SpeakerPassageResult(task.AskedWords.Count(),
            drafts.Count(d => d.Proposal),
            drafts.Count(d => d.Answer.Kind == SpeakerItemKinds.Unknown),
            drafts.Count(d => d.Answer.Kind == SpeakerItemKinds.Invalid),
            same, overtaken));
    }

    private static bool Unchanged(SpeakerStepValueRow asked, SpeakerStepValueRow now) =>
        asked.LxxRefId == now.LxxRefId && asked.Position == now.Position && asked.Occurrence == now.Occurrence && asked.Text == now.Text
        && asked.Origin == now.Origin && asked.SpeakerId == now.SpeakerId && (asked.AltSpeakerIds ?? []).SequenceEqual(now.AltSpeakerIds ?? []);
}
