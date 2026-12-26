using System.Security.Cryptography;
using System.Text;
using UnshackledWord.Application.Features.Seed.Anchoring;

namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>
/// The source words of one Elberfelder verse with the same values, counted. <see cref="Shared"/>: more than one STEP word stands at the position.
/// </summary>
public sealed class SpeakerQuoteRow
{
    public int HebRefId { get; set; }
    public string Origin { get; set; } = string.Empty;
    public int? SpeakerId { get; set; }
    public bool Alternative { get; set; }
    public bool Shared { get; set; }
    public int Words { get; set; }
}

/// <summary>The quoted words of the whole Bible and the verses that have a confirmed tag.</summary>
public sealed record SpeakerCalibrationData(IReadOnlyList<SpeakerQuoteRow> Quotes, IReadOnlyCollection<int> TaggedVerses);

/// <summary>A verse of the calibration with the speakers its task marks as <c>named</c>.</summary>
public sealed record SpeakerCalibrationVerse(int HebRefId, IReadOnlyList<int> NamedSpeakerIds)
{
    public SpeakerRunPassage Passage => new(HebRefId / 1_000_000, HebRefId / 1000 % 1000, HebRefId % 1000, HebRefId % 1000);
}

/// <summary>The calibration of <c>speaker-tag</c> (roadmap 0041.8b, 05c-ai-calibration.md): which verses, and what is withheld in their tasks. Pure.</summary>
public static class SpeakerCalibrationSet
{
    public const string Version = "speaker-calibration-1";

    public const int OldTestamentDialogues = 40;
    public const int NewTestamentDialogues = 30;
    public const int OldTestamentTurns = 15;
    public const int NewTestamentTurns = 15;
    public const int MaxPerChapter = 2;
    public const int MinTurnWords = 3;

    /// <summary>
    /// The verses of the examples of <c>speaker-tag-v1.md</c> (Elberfelder reference, BBCCCVVV): Judges 6:12–13, Matthew 8:2, John 4:15. A calibration
    /// never asks them.
    /// </summary>
    public static readonly IReadOnlyList<int> PromptVerses = [7006012, 7006013, 40008002, 43004015];

    /// <summary>The verses of the examples of 05a-ai-run.md "Package" (John 8:41, 1 Samuel 17:37, Matthew 22:42), also never asked.</summary>
    public static readonly IReadOnlyList<int> PlanVerses = [43008041, 9017037, 40022042];

    /// <summary>The verses in Bible order; fewer than 100 when there are not enough certain ones.</summary>
    public static IReadOnlyList<SpeakerCalibrationVerse> Select(SpeakerCalibrationData data)
    {
        var verses = data.Quotes.GroupBy(q => q.HebRefId).ToDictionary(g => g.Key, g => g.ToList());
        var excluded = PromptVerses.Concat(PlanVerses).Concat(data.TaggedVerses).ToHashSet();
        var certain = verses
            .Where(v => !excluded.Contains(v.Key) && v.Value.All(q => q.Origin == SpeakerOrigins.Span && q.SpeakerId is not null && !q.Alternative && !q.Shared))
            .Select(v => (Id: v.Key, Speakers: Speakers(v.Value), Words: v.Value.Sum(q => q.Words)))
            .ToList();

        var dialogues = certain.Where(v => v.Speakers.Count > 1).Select(v => v.Id).ToList();
        var turns = certain
            .Where(v => v.Speakers.Count == 1 && v.Words >= MinTurnWords
                        && new[] { v.Id - 1, v.Id + 1 }.Any(n => n / 1000 == v.Id / 1000 && verses.TryGetValue(n, out var other)
                                                                                  && Speakers(other).Any(s => s != v.Speakers[0])))
            .Select(v => v.Id)
            .ToList();

        var perChapter = new Dictionary<int, int>();
        var chosen = new List<int>();

        void Take(IEnumerable<int> ids, int count)
        {
            var taken = 0;
            foreach (var id in ids.OrderBy(Order, StringComparer.Ordinal))
            {
                if (taken == count)
                {
                    break;
                }

                var inChapter = perChapter.GetValueOrDefault(id / 1000);
                if (inChapter >= MaxPerChapter)
                {
                    continue;
                }

                perChapter[id / 1000] = inChapter + 1;
                chosen.Add(id);
                taken++;
            }
        }

        static bool OldTestament(int id) => id < 40_000_000;

        Take(dialogues.Where(OldTestament), OldTestamentDialogues);
        Take(dialogues.Where(id => !OldTestament(id)), NewTestamentDialogues);
        Take(turns.Where(OldTestament), OldTestamentTurns);
        Take(turns.Where(id => !OldTestament(id)), NewTestamentTurns);

        return Named(data.Quotes, chosen.Order());
    }

    /// <summary>
    /// The speakers of each verse; a verse with only one also gets the nearest other speaker of its chapter (the earlier verse first), so a task never
    /// names a single speaker as in no real dialogue gap.
    /// </summary>
    public static IReadOnlyList<SpeakerCalibrationVerse> Named(IReadOnlyList<SpeakerQuoteRow> quotes, IEnumerable<int> hebRefIds)
    {
        var chapters = quotes.Where(q => q.SpeakerId is not null).GroupBy(q => q.HebRefId / 1000)
            .ToDictionary(c => c.Key, c => c.GroupBy(q => q.HebRefId).ToDictionary(v => v.Key, v => Speakers(v)));

        return hebRefIds.Select(id =>
            {
                var chapter = chapters.GetValueOrDefault(id / 1000);
                var own = chapter?.GetValueOrDefault(id) ?? [];

                if (own.Count == 1)
                {
                    var other = chapter!.OrderBy(v => Math.Abs(v.Key - id)).ThenBy(v => v.Key)
                        .SelectMany(v => v.Value)
                        .Where(s => s != own[0])
                        .Take(1);
                    own = [.. own, .. other];
                }

                return new SpeakerCalibrationVerse(id, own);
            })
            .ToList();
    }

    /// <summary>
    /// The context words of a speech that runs over the border of the asked verses: the same speaker as an asked word, with neither another speaker nor
    /// the narrator between. They show <c>[open]</c>, or the context would give the answer away.
    /// </summary>
    public static IReadOnlySet<SpeakerWordRef> Withheld(IReadOnlyList<SpeakerPackageVerse> verses, SpeakerRunPassage passage)
    {
        var words = verses.SelectMany(v => v.Words.Select(w => (Word: w, Asked: v.HebRefId >= passage.FromHebRefId && v.HebRefId <= passage.ToHebRefId)))
            .ToList();
        var withheld = new HashSet<SpeakerWordRef>();

        for (var i = 0; i < words.Count; i++)
        {
            if (!words[i].Asked || Of(words[i].Word) is not { Speaker: { } speaker })
            {
                continue;
            }

            foreach (var step in (int[])[-1, 1])
            {
                for (var j = i + step; j >= 0 && j < words.Count; j += step)
                {
                    var (quoted, other) = Of(words[j].Word);
                    if (!quoted || (other is not null && other != speaker))
                    {
                        break;
                    }

                    if (!words[j].Asked && other == speaker)
                    {
                        withheld.Add(SpeakerProposalRules.Ref(words[j].Word));
                    }
                }
            }
        }

        return withheld;

        static (bool Quoted, int? Speaker) Of(SpeakerStepValueRow word) =>
            word.HasTag && word.TagWordHash == SourceKey.Hash(word.Text)
                ? (word.TagSpeakerId is not null, word.TagSpeakerId)
                : (word.Origin is not null, word.SpeakerId);
    }

    private static List<int> Speakers(IEnumerable<SpeakerQuoteRow> verse) =>
        verse.Where(q => q.SpeakerId is not null).Select(q => q.SpeakerId!.Value).Distinct().Order().ToList();

    private static string Order(int hebRefId) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"{Version}:{hebRefId}"))));
}
