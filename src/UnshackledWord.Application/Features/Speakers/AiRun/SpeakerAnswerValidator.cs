using System.Text;
using System.Text.Json;

namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>Values of <c>SpeakerRunItems.Kind</c>.</summary>
public static class SpeakerItemKinds
{
    public const string Speaker = "speaker";
    public const string Narrator = "narrator";
    public const string Unknown = "unknown";
    public const string Invalid = "invalid";
}

/// <summary>
/// One answered speech: the words <see cref="From"/> to <see cref="To"/> of the number map of its task. For <c>invalid</c> the reason is what was
/// refused.
/// </summary>
public sealed record SpeakerAnswerItem(string Kind, int From, int To, int? SpeakerId = null, string? Name = null, string? Confidence = null, string? Reason = null);

/// <summary>A refused task has a <see cref="Problem"/>; it has items only in the final check.</summary>
public sealed record SpeakerTaskResult(SpeakerRequestTask Request, string? Problem, IReadOnlyList<SpeakerAnswerItem> Items)
{
    public bool Accepted => Problem is null;
}

/// <summary><see cref="Unreadable"/>: the whole answer is no JSON object with <c>tasks</c>.</summary>
public sealed record SpeakerAnswerCheck(bool Unreadable, IReadOnlyList<SpeakerTaskResult> Tasks, IReadOnlyList<string> IgnoredTaskIds)
{
    /// <summary>The refused and missing tasks with their problem, for the one retry.</summary>
    public IReadOnlyList<SpeakerRequestTask> Retry() => Tasks.Where(t => !t.Accepted).Select(t => t.Request with { Problem = t.Problem }).ToList();
}

/// <summary>Parses, repairs and checks an answer of <c>speaker-tag</c> (roadmap 0041.8a, 05a-ai-run.md "Answer"), pure. Each task is checked alone.</summary>
public static class SpeakerAnswerValidator
{
    public const int MaxProblem = 300;
    public const int MaxReason = 200;
    public const int MaxName = 80;
    public const int MaxExtension = 3;

    public const string NoJson = "The answer was no JSON object of the schema.";
    public const string NoAnswer = "No answer for this task.";

    private const string Jesus = "jesus";

    private sealed record Range(int From, int To, string Kind, SpeakerRow? Speaker, string? Name, string Confidence, string? Reason);

    /// <param name="requests">The tasks of the request, with their ids.</param>
    /// <param name="speakers">All speakers, not only those listed in the tasks.</param>
    /// <param name="final">True for the second answer: the valid ranges of a refused task are kept and the rest becomes <c>invalid</c>.</param>
    public static SpeakerAnswerCheck Check(IReadOnlyList<SpeakerRequestTask> requests, string answer, IReadOnlyCollection<SpeakerRow> speakers, bool final = false)
    {
        var byKey = speakers.ToDictionary(s => s.Key, StringComparer.OrdinalIgnoreCase);
        var given = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var ignored = new List<string>();
        var unreadable = !TryRead(answer, out var tasks);

        foreach (var task in tasks)
        {
            var id = task.ValueKind == JsonValueKind.Object && task.TryGetProperty("id", out var value) ? Scalar(value) : null;

            if (id is null || requests.All(r => r.Id != id) || !given.TryAdd(id, task))
            {
                ignored.Add(id ?? string.Empty);
            }
        }

        var results = requests.Select(request =>
            {
                var problems = new List<string>();
                var ranges = new List<Range>();

                if (given.TryGetValue(request.Id, out var task))
                {
                    ranges = Read(request.Task, task, byKey, problems);
                }
                else
                {
                    problems.Add(unreadable ? NoJson : NoAnswer);
                }

                var problem = problems.Count == 0 ? null : Cut(string.Join(' ', problems.Distinct()), MaxProblem);
                IReadOnlyList<SpeakerAnswerItem> items = problem is null || final ? Items(request.Task, ranges, problem) : [];

                return new SpeakerTaskResult(request, problem, items);
            })
            .ToList();

        return new SpeakerAnswerCheck(unreadable, results, ignored);
    }

    private static bool TryRead(string answer, out List<JsonElement> tasks)
    {
        tasks = [];
        try
        {
            using var document = JsonDocument.Parse(answer);

            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("tasks", out var array)
                || array.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            tasks = array.EnumerateArray().Select(e => e.Clone()).ToList();

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The ranges that pass on their own and do not overlap an earlier one; everything wrong is added to <paramref name="problems"/>.</summary>
    private static List<Range> Read(SpeakerPackageTask task, JsonElement answer, IReadOnlyDictionary<string, SpeakerRow> byKey, List<string> problems)
    {
        var ranges = new List<Range>();

        if (!answer.TryGetProperty("ranges", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            problems.Add("The task has no ranges array.");

            return ranges;
        }

        var parsed = new List<Range>();

        foreach (var element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object || Number(element, "from") is not { } from || Number(element, "to") is not { } to)
            {
                problems.Add("A range needs the integers from and to.");

                continue;
            }

            var label = $"Range {from}-{to}:";

            if (from < 1 || to > task.Words.Count || from > to)
            {
                problems.Add($"{label} numbers must be 1 to {task.Words.Count} with from not after to.");

                continue;
            }

            var raw = Text(element, "speaker");
            var (kind, speaker) = Resolve(task, raw, byKey);

            if (kind is null)
            {
                problems.Add($"{label} unknown key '{Cut(Clean(raw) ?? string.Empty, 40)}'; use a key of the list, narrator or unknown.");

                continue;
            }

            if (speaker is not null && task.Passage.BibleBookId <= 39 && speaker.Key == Jesus)
            {
                problems.Add($"{label} Jesus is never a speaker in the Old Testament.");

                continue;
            }

            var confidence = Text(element, "confidence")?.Trim().ToLowerInvariant();
            parsed.Add(new Range(from, to, kind, speaker,
                kind == SpeakerItemKinds.Unknown ? Cut(Clean(Text(element, "name")), MaxName) : null,
                confidence == "high" ? "high" : "low",
                Cut(Clean(Text(element, "reason")), MaxReason)));
        }

        foreach (var range in Joined(task, parsed.OrderBy(r => r.From).ThenBy(r => r.To).ToList()))
        {
            if (BlockProblem(task, range) is { } problem)
            {
                problems.Add($"Range {range.From}-{range.To}: {problem}");
            }
            else if (ranges.Count > 0 && range.From <= ranges[^1].To)
            {
                problems.Add($"Range {range.From}-{range.To}: ranges must not overlap.");
            }
            else
            {
                ranges.Add(range);
            }
        }

        var uncovered = task.AskedWords.Where(w => !ranges.Any(r => r.From <= w.Number && w.Number <= r.To)).Select(w => w.Number).ToList();
        if (uncovered.Count > 0)
        {
            problems.Add($"Asked numbers without a range: {Numbers(uncovered)}.");
        }

        return ranges;
    }

    private static (string? Kind, SpeakerRow? Speaker) Resolve(SpeakerPackageTask task, string? raw, IReadOnlyDictionary<string, SpeakerRow> byKey)
    {
        var text = raw?.Trim().Trim('[', ']').TrimEnd('~', '!').Trim();

        if (string.IsNullOrEmpty(text))
        {
            return (null, null);
        }

        if (text.Equals(SpeakerItemKinds.Narrator, StringComparison.OrdinalIgnoreCase))
        {
            return (SpeakerItemKinds.Narrator, null);
        }

        if (text.Equals(SpeakerItemKinds.Unknown, StringComparison.OrdinalIgnoreCase))
        {
            return (SpeakerItemKinds.Unknown, null);
        }

        if (byKey.TryGetValue(text, out var speaker))
        {
            return (SpeakerItemKinds.Speaker, speaker);
        }

        var named = task.Speakers.Where(s => s.Name.Equals(text, StringComparison.OrdinalIgnoreCase)).ToList();

        return named.Count == 1 && byKey.TryGetValue(named[0].Key, out speaker) ? (SpeakerItemKinds.Speaker, speaker) : (null, null);
    }

    /// <summary>Adjacent ranges of one speaker with no word between become one, with the first reason; never across two asked blocks.</summary>
    private static List<Range> Joined(SpeakerPackageTask task, List<Range> ranges)
    {
        var joined = new List<Range>();

        foreach (var range in ranges)
        {
            if (joined.Count > 0 && joined[^1] is var last && range.From == last.To + 1 && range.Kind == last.Kind && range.Speaker?.Id == last.Speaker?.Id
                && range.Name == last.Name && BlockProblem(task, last with { To = range.To }) is null)
            {
                joined[^1] = last with { To = range.To, Confidence = last.Confidence == "low" ? "low" : range.Confidence };
            }
            else
            {
                joined.Add(range);
            }
        }

        return joined;
    }

    /// <summary>A range lies in one asked block, extended by at most <see cref="MaxExtension"/> words of <c>[narrator~]</c> at each end.</summary>
    private static string? BlockProblem(SpeakerPackageTask task, Range range)
    {
        var blocks = task.AskedBlocks.Where(b => b.From <= range.To && range.From <= b.To).ToList();

        if (blocks.Count == 0)
        {
            return "it holds no asked word.";
        }

        if (blocks.Count > 1)
        {
            return "split at the words of the narrator.";
        }

        var (first, last) = blocks[0];
        var before = Math.Max(0, first - range.From);
        var after = Math.Max(0, range.To - last);

        if (before == 0 && after == 0)
        {
            return null;
        }

        var outside = task.Words.Skip(range.From - 1).Take(before).Concat(task.Words.Skip(last).Take(after));

        return before > MaxExtension || after > MaxExtension || range.Kind is SpeakerItemKinds.Narrator or SpeakerItemKinds.Unknown
               || outside.Any(w => w.Mark.Kind != SpeakerMarkKind.SourceNarrator)
            ? $"beyond the asked words only a speaker may take up to {MaxExtension} words marked [narrator~] at each end."
            : null;
    }

    /// <summary>The accepted ranges, and for a refused task one <c>invalid</c> item per asked block with words left.</summary>
    private static List<SpeakerAnswerItem> Items(SpeakerPackageTask task, List<Range> ranges, string? problem)
    {
        var items = ranges
            .Select(r => new SpeakerAnswerItem(r.Kind, r.From, r.To, r.Speaker?.Id, r.Name, r.Confidence, r.Reason))
            .ToList();

        if (problem is not null)
        {
            foreach (var (from, to) in task.AskedBlocks)
            {
                // the uncovered words of a block, split where an accepted range lies between them
                int? start = null;
                for (var number = from; number <= to + 1; number++)
                {
                    var free = number <= to && !ranges.Any(r => r.From <= number && number <= r.To);
                    if (free)
                    {
                        start ??= number;
                    }
                    else if (start is { } first)
                    {
                        items.Add(new SpeakerAnswerItem(SpeakerItemKinds.Invalid, first, number - 1, Reason: Cut(problem, MaxReason)));
                        start = null;
                    }
                }
            }
        }

        return items.OrderBy(i => i.From).ToList();
    }

    private static string? Scalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => StringOf(value)?.Trim(),
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    };

    private static int? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? StringOf(value) : null;

    /// <summary>Null for an escape that is no character (half a surrogate pair): one bad string must not lose the whole answer.</summary>
    private static string? StringOf(JsonElement value)
    {
        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>One line without control characters; null when nothing is left.</summary>
    private static string? Clean(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var line = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            var next = char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c;
            if (next != ' ' || (line.Length > 0 && line[^1] != ' '))
            {
                line.Append(next);
            }
        }

        var result = line.ToString().TrimEnd();

        return result.Length == 0 ? null : result;
    }

    private static string? Cut(string? text, int max)
    {
        if (text is null || text.Length <= max)
        {
            return text;
        }

        return text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];
    }

    private static string Numbers(IReadOnlyList<int> numbers)
    {
        var parts = new List<(int From, int To)>();
        foreach (var number in numbers)
        {
            if (parts.Count > 0 && parts[^1].To == number - 1)
            {
                parts[^1] = (parts[^1].From, number);
            }
            else
            {
                parts.Add((number, number));
            }
        }

        return string.Join(',', parts.Select(p => p.From == p.To ? $"{p.From}" : $"{p.From}-{p.To}"));
    }
}
