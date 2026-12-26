using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>One Elberfelder verse with its STEP words in text order and the German text.</summary>
public sealed record SpeakerPackageVerse(int HebRefId, IReadOnlyList<SpeakerStepValueRow> Words, string German);

/// <summary>
/// Everything one task is built from. <paramref name="Verses"/> are the context before, the passage and the context after, in text order.
/// <paramref name="Answered"/> are words with a pending or rejected item or an <c>unknown</c> one; <paramref name="Pending"/> those with a pending one.
/// <paramref name="Withheld"/> words show <c>[open]</c> in the context, and <paramref name="NamedSpeakerIds"/> replaces the named speakers (both for the
/// calibration).
/// </summary>
public sealed record SpeakerPackageInput(
    SpeakerRunPassage Passage,
    string Selection,
    bool AskAgain,
    IReadOnlyList<SpeakerPackageVerse> Verses,
    IReadOnlySet<SpeakerWordRef> Answered,
    IReadOnlySet<SpeakerWordRef> Pending,
    IReadOnlyDictionary<int, SpeakerRow> Speakers,
    IReadOnlyList<SpeakerChapterCount> BookCounts,
    IReadOnlySet<SpeakerWordRef>? Withheld = null,
    IReadOnlyList<int>? NamedSpeakerIds = null);

public enum SpeakerMarkKind
{
    Asked,
    Source,
    Confirmed,
    SourceNarrator,
    ConfirmedNarrator,
    Open,
}

/// <summary>What a word shows in the text of a package; <see cref="Key"/> only for <c>Source</c> and <c>Confirmed</c>.</summary>
public readonly record struct SpeakerMark(SpeakerMarkKind Kind, string? Key = null)
{
    public override string ToString() => Kind switch
    {
        SpeakerMarkKind.Asked => "[?]",
        SpeakerMarkKind.Source => $"[{Key}~]",
        SpeakerMarkKind.Confirmed => $"[{Key}!]",
        SpeakerMarkKind.SourceNarrator => "[narrator~]",
        SpeakerMarkKind.ConfirmedNarrator => "[narrator!]",
        _ => "[open]",
    };
}

/// <summary>A numbered word of an asked verse; numbers that are not asked allow a border to be moved.</summary>
public sealed record SpeakerTaskWord(int Number, int HebRefId, SpeakerStepValueRow Value, SpeakerMark Mark)
{
    public bool Asked => Mark.Kind == SpeakerMarkKind.Asked;

    public SpeakerWordRef Ref => SpeakerProposalRules.Ref(Value);
}

/// <summary>One verse as it is sent.</summary>
public sealed record SpeakerTaskVerse(string Reference, bool Ask, string Text, string German);

/// <summary>One task without its id. <see cref="Words"/> is the number map: the word with number n stands at index n - 1.</summary>
public sealed record SpeakerPackageTask(
    SpeakerRunPassage Passage,
    IReadOnlyList<SpeakerPackageSpeaker> Speakers,
    IReadOnlyList<SpeakerTaskVerse> Verses,
    IReadOnlyList<SpeakerTaskWord> Words)
{
    public IEnumerable<SpeakerTaskWord> AskedWords => Words.Where(w => w.Asked);

    /// <summary>Unbroken runs of asked numbers.</summary>
    public IReadOnlyList<(int From, int To)> AskedBlocks
    {
        get
        {
            var blocks = new List<(int From, int To)>();
            foreach (var word in AskedWords)
            {
                if (blocks.Count > 0 && blocks[^1].To == word.Number - 1)
                {
                    blocks[^1] = (blocks[^1].From, word.Number);
                }
                else
                {
                    blocks.Add((word.Number, word.Number));
                }
            }

            return blocks;
        }
    }

    /// <summary>The numbers to decide, e.g. <c>11-20,24</c>.</summary>
    public string Answer => string.Join(',', AskedBlocks.Select(b => b.From == b.To ? $"{b.From}" : $"{b.From}-{b.To}"));
}

/// <summary>A task in a request; <see cref="Problem"/> only when it is asked a second time.</summary>
public sealed record SpeakerRequestTask(string Id, SpeakerPackageTask Task, string? Problem = null);

/// <summary>The package of the AI mode <c>speaker-tag</c> (roadmap 0041.8a, 05a-ai-run.md "Package"), pure.</summary>
public static partial class SpeakerPackage
{
    public const string UserIntro =
        "Decide who speaks the asked words of every task; where a task has a `problem`, your earlier answer to it was refused: answer the whole task again. "
        + "Reply with the JSON object of the schema and nothing else.";

    public const int ContextVerses = 2;
    public const int MaxTasksPerRequest = 6;
    public const int MaxTokensPerRequest = 4000;

    private const double CharsPerToken = 3.5;

    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Null when no word of the passage is asked any more.</summary>
    public static SpeakerPackageTask? BuildTask(SpeakerPackageInput input)
    {
        var numbered = new List<SpeakerTaskWord>();
        var verses = new List<SpeakerTaskVerse>();
        var named = new HashSet<int>();
        var chapters = new HashSet<int>();

        foreach (var verse in input.Verses)
        {
            var ask = verse.HebRefId >= input.Passage.FromHebRefId && verse.HebRefId <= input.Passage.ToHebRefId;
            var text = new StringBuilder();
            SpeakerMark? last = null;

            foreach (var word in verse.Words)
            {
                var reference = SpeakerProposalRules.Ref(word);
                var asked = ask && SpeakerRunSelections.IsAsked(input.Selection, word, input.Answered.Contains(reference), input.AskAgain);
                var mark = asked ? new SpeakerMark(SpeakerMarkKind.Asked) : MarkOf(input, word, reference);

                if (text.Length > 0)
                {
                    text.Append(' ');
                }

                if (mark != last)
                {
                    text.Append(mark.ToString()).Append(' ');
                    last = mark;
                }

                if (ask)
                {
                    numbered.Add(new SpeakerTaskWord(numbered.Count + 1, verse.HebRefId, word, mark));
                    text.Append(numbered.Count).Append(':');
                }

                text.Append(Clean(word.Text));

                if (asked)
                {
                    chapters.Add(word.LxxRefId / 1000);
                    named.UnionWith(word.AltSpeakerIds ?? []);

                    if (input.Selection is SpeakerRunSelections.Uncertain or SpeakerRunSelections.Range && word.SpeakerId is { } source)
                    {
                        named.Add(source);
                    }
                }
            }

            verses.Add(new SpeakerTaskVerse($"{verse.HebRefId / 1000 % 1000},{verse.HebRefId % 1000}", ask, text.ToString(), verse.German));
        }

        if (!numbered.Any(w => w.Asked))
        {
            return null;
        }

        var speakers = SpeakerCandidates.Select(new SpeakerCandidateInput(
            input.NamedSpeakerIds is null ? named : input.NamedSpeakerIds.ToList(),
            string.Join(' ', input.Verses.Select(v => v.German)),
            chapters,
            input.BookCounts,
            input.Speakers));

        return new SpeakerPackageTask(input.Passage, speakers, verses, numbered);
    }

    /// <summary>The package JSON without line breaks, keys and order as in 05a.</summary>
    public static string Json(IEnumerable<SpeakerRequestTask> tasks) => JsonSerializer.Serialize(new { tasks = tasks.Select(Dto).ToList() }, Options);

    public static string UserMessage(string packageJson) => UserIntro + "\n\n" + packageJson;

    /// <summary>
    /// Text sent to the model (never stored or hashed): without <c>[ ]</c>, <c>¶</c>, the section marks ס and פ at the end of a word, and the Hebrew
    /// accents U+0591–05AF, U+05BD and U+05C0. The vowels stay.
    /// </summary>
    public static string Clean(string word)
    {
        var text = new StringBuilder(word.Length);
        foreach (var c in word)
        {
            if (c is not ('[' or ']' or '¶' or (>= '\u0591' and <= '\u05AF') or '\u05BD' or '\u05C0'))
            {
                text.Append(c);
            }
        }

        return SectionMarks().Replace(text.ToString(), string.Empty).Trim();
    }

    /// <summary>ASCII characters 1, all others 2, divided by 3.5 (the rule of <c>AgentPackageBuilder</c>).</summary>
    public static long EstimateTokens(string text) => (long)Math.Ceiling(text.Sum(c => c < 128 ? 1 : 2) / CharsPerToken);

    public static long EstimateTokens(SpeakerPackageTask task) => EstimateTokens(JsonSerializer.Serialize(Dto(new SpeakerRequestTask("1", task)), Options));

    /// <summary>Tasks in order until <see cref="MaxTasksPerRequest"/> or <see cref="MaxTokensPerRequest"/> would be exceeded; a larger task goes alone.</summary>
    public static List<List<SpeakerPackageTask>> Batches(IEnumerable<SpeakerPackageTask> tasks)
    {
        var batches = new List<List<SpeakerPackageTask>>();
        long tokens = 0;

        foreach (var task in tasks)
        {
            var size = EstimateTokens(task);

            if (batches.Count == 0 || batches[^1].Count >= MaxTasksPerRequest || tokens + size > MaxTokensPerRequest)
            {
                batches.Add([]);
                tokens = 0;
            }

            batches[^1].Add(task);
            tokens += size;
        }

        return batches;
    }

    /// <summary>Output estimate of one request (05c): <c>20 + 15 × tasks + 70 × speeches</c>.</summary>
    public static long EstimateOutputTokens(IReadOnlyList<SpeakerPackageTask> batch) =>
        20 + 15L * batch.Count + 70L * batch.Sum(t => Math.Max(t.AskedBlocks.Count, (t.AskedWords.Count() + 24) / 25));

    private static object Dto(SpeakerRequestTask request) => new
    {
        id = request.Id,
        speakers = request.Task.Speakers.Select(s => new { key = s.Key, name = s.Name, named = s.Named ? true : (bool?)null }).ToList(),
        answer = request.Task.Answer,
        verses = request.Task.Verses.Select(v => new { v = v.Reference, ask = v.Ask ? true : (bool?)null, text = v.Text, de = v.German }).ToList(),
        problem = request.Problem,
    };

    /// <summary>The mark of a word that is not asked. A confirmed tag wins unless its word changed; a pending proposal is never shown as known.</summary>
    private static SpeakerMark MarkOf(SpeakerPackageInput input, SpeakerStepValueRow word, SpeakerWordRef reference)
    {
        if (input.Withheld?.Contains(reference) == true)
        {
            return new SpeakerMark(SpeakerMarkKind.Open);
        }

        if (word.HasTag && word.TagWordHash == Seed.Anchoring.SourceKey.Hash(word.Text))
        {
            return word.TagSpeakerId is { } tagged
                ? Named(input, SpeakerMarkKind.Confirmed, tagged)
                : new SpeakerMark(SpeakerMarkKind.ConfirmedNarrator);
        }

        if (input.Pending.Contains(reference))
        {
            return new SpeakerMark(SpeakerMarkKind.Open);
        }

        if (word.Origin is null)
        {
            return new SpeakerMark(SpeakerMarkKind.SourceNarrator);
        }

        return word.SpeakerId is { } speaker ? Named(input, SpeakerMarkKind.Source, speaker) : new SpeakerMark(SpeakerMarkKind.Open);
    }

    private static SpeakerMark Named(SpeakerPackageInput input, SpeakerMarkKind kind, int speakerId) =>
        input.Speakers.TryGetValue(speakerId, out var speaker) ? new SpeakerMark(kind, speaker.Key) : new SpeakerMark(SpeakerMarkKind.Open);

    [GeneratedRegex(@"(\s+[ספ])+\s*$")]
    private static partial Regex SectionMarks();
}
