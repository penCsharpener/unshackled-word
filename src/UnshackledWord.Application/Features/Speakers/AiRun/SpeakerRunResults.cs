namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>
/// <c>SpeakerRunPassages."Result"</c>. <see cref="Words"/> and <see cref="Same"/> count words; <see cref="Proposed"/>, <see cref="Unknown"/>,
/// <see cref="Invalid"/> and <see cref="Overtaken"/> count items (speeches). A calibration passage has only <see cref="Words"/> and
/// <see cref="Calibration"/>.
/// </summary>
public sealed record SpeakerPassageResult(int Words = 0, int Proposed = 0, int Unknown = 0, int Invalid = 0, int Same = 0, int Overtaken = 0,
    SpeakerScore? Calibration = null);

/// <summary>A deviation of a calibration answer; <see cref="From"/>, <see cref="To"/> are numbers of the task.</summary>
public sealed record SpeakerScoreDifference(string Kind, int BibleBookId, int Chapter, int Verse, int From, int To, string Words, int? Expected,
    string Answer, int? Answered, string? Confidence, string? Reason);

/// <summary>Counts of one calibration passage or, added up, of a calibration run (05c "What is compared"). All but the speeches count words.</summary>
public sealed record SpeakerScore(int Words, int Matching, int Wrong, int Unknown, int Border, int Speeches, int SpeechesRight,
    IReadOnlyList<SpeakerScoreDifference> Differences);
