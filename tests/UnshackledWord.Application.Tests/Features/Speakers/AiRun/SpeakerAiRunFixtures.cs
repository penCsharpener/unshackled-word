using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Application.Features.Speakers.AiRun;

namespace UnshackledWord.Application.Tests.Features.Speakers.AiRun;

/// <summary>Small fixtures of the <c>speaker-tag</c> tests: a few verses, written as words with their source value.</summary>
internal static class SpeakerAiRunFixtures
{
    public const int Jesus = 1;
    public const int Believers = 2;
    public const int God = 3;
    public const int Abraham = 4;
    public const int TheJews = 5;
    public const int Pharisees = 6;
    public const int David = 7;
    public const int Saul = 8;

    public static readonly IReadOnlyDictionary<int, SpeakerRow> Speakers = new[]
    {
        Speaker(Jesus, "jesus", "Jesus", null),
        Speaker(Believers, "jews-who-had-believed-jesus", "Juden, die Jesus geglaubt hatten", 40),
        Speaker(God, "god", "Gott", 0),
        Speaker(Abraham, "abraham", "Abraham", 3),
        Speaker(TheJews, "the-jews", "Juden", 4),
        Speaker(Pharisees, "pharisees", "Pharisäer", 5),
        Speaker(David, "david", "David", 1),
        Speaker(Saul, "saul", "Saul", 2),
    }.ToDictionary(s => s.Id);

    private static SpeakerRow Speaker(int id, string key, string name, int? rank) => new() { Id = id, Key = key, NameDe = name, NameEn = key, ColorRank = rank };

    /// <summary>A verse of words; <paramref name="runs"/> are text and source value, one value for all words of a run.</summary>
    public static SpeakerPackageVerse Verse(int hebRefId, string german, params (string Text, Source Source)[] runs)
    {
        var words = runs.SelectMany(r => r.Text.Split(' ').Select(text => (text, r.Source)))
            .Select((w, i) => Word(hebRefId, i + 1, w.text, w.Source))
            .ToList();

        return new SpeakerPackageVerse(hebRefId, words, german);
    }

    public static SpeakerStepValueRow Word(int lxxRefId, int position, string text, Source source, short occurrence = 0) => new()
    {
        StepWordId = lxxRefId % 100_000 * 1000 + position * 10 + occurrence,
        LxxRefId = lxxRefId,
        Position = position,
        Occurrence = occurrence,
        Text = text,
        Origin = source.Origin,
        SpeakerId = source.SpeakerId,
        AltSpeakerIds = source.Alternatives,
    };

    public sealed record Source(string? Origin, int? SpeakerId = null, int[]? Alternatives = null);

    public static readonly Source Narrator = new(null);

    public static Source Says(int speaker, params int[] alternatives) => new("span", speaker, alternatives.Length == 0 ? null : alternatives);

    public static Source Open(params int[] alternatives) => new("open", null, alternatives.Length == 0 ? null : alternatives);

    public static SpeakerPackageInput Input(IReadOnlyList<SpeakerPackageVerse> verses, SpeakerRunPassage passage, string selection = SpeakerRunSelections.Gaps,
        IReadOnlySet<SpeakerWordRef>? answered = null, IReadOnlySet<SpeakerWordRef>? pending = null, IReadOnlyList<SpeakerChapterCount>? counts = null,
        bool askAgain = false) =>
        new(passage, selection, askAgain, verses, answered ?? new HashSet<SpeakerWordRef>(), pending ?? new HashSet<SpeakerWordRef>(), Speakers, counts ?? []);
}
