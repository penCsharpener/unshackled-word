namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>The calibration of <c>speaker-tag</c> (05c-ai-calibration.md). The choice of the verses comes with 0041.8b.</summary>
public static class SpeakerCalibrationSet
{
    /// <summary>
    /// The verses of the examples of <c>speaker-tag-v1.md</c> (Elberfelder reference, BBCCCVVV): Judges 6:12–13, Matthew 8:2, John 4:15. A calibration
    /// never asks them.
    /// </summary>
    public static readonly IReadOnlyList<int> PromptVerses = [7006012, 7006013, 40008002, 43004015];
}
