namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>Compares the answer of a calibration task with the source (roadmap 0041.8b, 05c-ai-calibration.md "What is compared"), pure.</summary>
public static class SpeakerCalibrationScore
{
    public const string Wrong = "wrong";
    public const string Unknown = "unknown";
    public const string Border = "border";

    public const double PassedAgreement = 0.95;
    public const double PassedUnknownShare = 0.20;
    public const int MaxBorder = 3;

    /// <summary>Matching of the answered words; <c>unknown</c> does not count, narrator words added at a border count in neither number.</summary>
    public static double Agreement(SpeakerScore score) => score.Words == score.Unknown ? 0 : (double)score.Matching / (score.Words - score.Unknown);

    public static double UnknownShare(SpeakerScore score) => score.Words == 0 ? 0 : (double)score.Unknown / score.Words;

    public static bool Passed(SpeakerScore score) => score.Words > 0 && Agreement(score) >= PassedAgreement && UnknownShare(score) <= PassedUnknownShare;

    public static SpeakerScore Add(IEnumerable<SpeakerScore> scores) => scores.Aggregate(new SpeakerScore(0, 0, 0, 0, 0, 0, 0, []),
        (a, b) => new SpeakerScore(a.Words + b.Words, a.Matching + b.Matching, a.Wrong + b.Wrong, a.Unknown + b.Unknown, a.Border + b.Border,
            a.Speeches + b.Speeches, a.SpeechesRight + b.SpeechesRight, [.. a.Differences, .. b.Differences]));

    /// <param name="task">The calibration task: the speaker of an asked word in the source is the expected one.</param>
    /// <param name="items">The accepted answer after the retry.</param>
    public static SpeakerScore Score(SpeakerPackageTask task, IReadOnlyList<SpeakerAnswerItem> items)
    {
        SpeakerAnswerItem? Item(int number) => items.FirstOrDefault(i => i.From <= number && number <= i.To);

        var speeches = new List<List<SpeakerTaskWord>>();
        foreach (var word in task.AskedWords)
        {
            if (speeches.Count > 0 && speeches[^1][^1].Number == word.Number - 1 && speeches[^1][^1].Value.SpeakerId == word.Value.SpeakerId)
            {
                speeches[^1].Add(word);
            }
            else
            {
                speeches.Add([word]);
            }
        }

        int matching = 0, wrong = 0, unknown = 0, border = 0, right = 0;
        var deviating = new List<(SpeakerTaskWord Word, string Kind, int? Expected)>();

        foreach (var speech in speeches)
        {
            // null = matching
            var kinds = speech.Select(w => Item(w.Number) switch
                {
                    { Kind: SpeakerItemKinds.Speaker } i when i.SpeakerId == w.Value.SpeakerId => null,
                    { Kind: SpeakerItemKinds.Speaker or SpeakerItemKinds.Narrator } => Wrong,
                    _ => Unknown,
                })
                .ToArray();

            var matches = kinds.Count(k => k is null);
            matching += matches;

            if (matches * 2 >= speech.Count)
            {
                right++;

                var start = kinds.TakeWhile(k => k == Wrong).Count();
                var end = kinds.Reverse().TakeWhile(k => k == Wrong).Count();

                if (start <= MaxBorder)
                {
                    Array.Fill(kinds, Border, 0, start);
                }

                if (end <= MaxBorder)
                {
                    Array.Fill(kinds, Border, kinds.Length - end, end);
                }
            }

            wrong += kinds.Count(k => k == Wrong);
            unknown += kinds.Count(k => k == Unknown);
            border += kinds.Count(k => k == Border);
            deviating.AddRange(speech.Select((w, i) => (w, kinds[i]!, w.Value.SpeakerId)).Where(x => x.Item2 is not null));
        }

        // narrator words a speaker took in beyond the asked words
        foreach (var word in task.Words.Where(w => !w.Asked && Item(w.Number) is { Kind: SpeakerItemKinds.Speaker }))
        {
            border++;
            deviating.Add((word, Border, null));
        }

        return new SpeakerScore(task.AskedWords.Count(), matching, wrong, unknown, border, speeches.Count, right, Differences(task, deviating, Item));
    }

    private static List<SpeakerScoreDifference> Differences(SpeakerPackageTask task, List<(SpeakerTaskWord Word, string Kind, int? Expected)> deviating,
        Func<int, SpeakerAnswerItem?> item)
    {
        var result = new List<SpeakerScoreDifference>();
        SpeakerAnswerItem? last = null;

        foreach (var (word, kind, expected) in deviating.OrderBy(d => d.Word.Number))
        {
            var answer = item(word.Number);

            if (result.Count > 0 && result[^1] is var previous && previous.To == word.Number - 1 && previous.Kind == kind && previous.Expected == expected
                && ReferenceEquals(last, answer))
            {
                result[^1] = previous with { To = word.Number, Words = $"{previous.Words} {word.Value.Text}" };
                continue;
            }

            last = answer;
            result.Add(new SpeakerScoreDifference(kind, task.Passage.BibleBookId, task.Passage.Chapter, word.HebRefId % 1000, word.Number, word.Number,
                word.Value.Text, expected, answer?.Kind ?? SpeakerItemKinds.Invalid, answer?.SpeakerId, answer?.Confidence, answer?.Reason));
        }

        return result;
    }
}
