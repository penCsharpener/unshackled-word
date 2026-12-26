namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>
/// The selections of a <c>speaker-tag</c> run (roadmap 0041.8a, 05a-ai-run.md "Selection"), pure. The planning query of <c>gaps</c> and <c>uncertain</c>
/// and <see cref="IsAsked"/>, which decides again when a package is built, follow the same rule.
/// </summary>
public static class SpeakerRunSelections
{
    public const string Gaps = "gaps";
    public const string Uncertain = "uncertain";
    public const string Range = "range";
    public const string Calibration = "calibration";

    /// <summary>Most verses of a <c>range</c> run.</summary>
    public const int MaxRangeVerses = 300;

    /// <summary>Highest <c>limit</c> (passages) of a run.</summary>
    public const int MaxLimit = 2000;

    public static bool IsValid(string? selection) => selection is Gaps or Uncertain or Range or Calibration;

    /// <summary>True when the source value of the word belongs to the selection; <c>range</c> takes every word, also those of the narrator.</summary>
    public static bool Matches(string selection, SpeakerStepValueRow word) => selection switch
    {
        Gaps => word.Origin is not null && word.SpeakerId is null,
        Uncertain => word.SpeakerId is not null && word.AltSpeakerIds is { Length: > 0 },
        Range => true,
        Calibration => word.Origin is not null,
        _ => throw new ArgumentOutOfRangeException(nameof(selection), selection, "Unknown selection."),
    };

    /// <summary>
    /// Whether the word is asked now. A confirmed tag is never asked. A word answered before (item pending or rejected, or answered <c>unknown</c>) only
    /// with <paramref name="askAgain"/>; a calibration stores nothing and ignores earlier answers.
    /// </summary>
    public static bool IsAsked(string selection, SpeakerStepValueRow word, bool answered, bool askAgain) =>
        !word.HasTag && (askAgain || !answered || selection == Calibration) && Matches(selection, word);
}
