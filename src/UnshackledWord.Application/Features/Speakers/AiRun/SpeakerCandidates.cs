namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>Words a speaker has in a STEP chapter (<c>LxxRefId / 1000</c>), from source and confirmed tags.</summary>
public sealed record SpeakerChapterCount(int StepChapter, int SpeakerId, int Words);

/// <summary>One entry of the speaker list of a task. <see cref="Named"/>: a second source names this speaker in the asked verses.</summary>
public sealed record SpeakerPackageSpeaker(int Id, string Key, string Name, bool Named);

/// <summary>
/// <paramref name="Named"/> are the speakers of the asked words; <paramref name="GermanText"/> all German verses of the package;
/// <paramref name="Chapters"/> the STEP chapters of the asked words; <paramref name="BookCounts"/> those of the whole book.
/// </summary>
public sealed record SpeakerCandidateInput(
    IReadOnlyCollection<int> Named,
    string GermanText,
    IReadOnlyCollection<int> Chapters,
    IReadOnlyList<SpeakerChapterCount> BookCounts,
    IReadOnlyDictionary<int, SpeakerRow> Speakers);

/// <summary>
/// The speaker list of a task (roadmap 0041.8a, 05a-ai-run.md "Speakers"), pure. Within a group the order is <c>ColorRank</c> (Jesus first), so the
/// order says nothing about the answer.
/// </summary>
public static class SpeakerCandidates
{
    public const int Max = 20;
    public const int MaxFromText = 6;
    public const int FillUpTo = 12;

    public static List<SpeakerPackageSpeaker> Select(SpeakerCandidateInput input)
    {
        var result = new List<SpeakerPackageSpeaker>();
        var taken = new HashSet<int>();

        void Add(IEnumerable<int> ids, bool named, int count = Max)
        {
            var added = Ordered(ids.Where(id => !taken.Contains(id)), input.Speakers)
                .Take(Math.Min(count, Max - result.Count))
                .ToList();

            foreach (var speaker in added)
            {
                taken.Add(speaker.Id);
                result.Add(new SpeakerPackageSpeaker(speaker.Id, speaker.Key, speaker.NameDe, named));
            }
        }

        Add(input.Named, true);

        var words = Words(input.GermanText);
        Add(input.Speakers.Values.Where(s => IsOneWord(s.NameDe) && words.Contains(s.NameDe)).Select(s => s.Id), false, MaxFromText);

        var chapters = input.Chapters.ToHashSet();
        Add(input.BookCounts.Where(c => chapters.Contains(c.StepChapter)).Select(c => c.SpeakerId), false);

        var neighbours = chapters.SelectMany(c => new[] { c - 1, c + 1 }).ToHashSet();
        Add(input.BookCounts.Where(c => neighbours.Contains(c.StepChapter)).Select(c => c.SpeakerId), false);

        if (result.Count < FillUpTo)
        {
            var most = input.BookCounts.GroupBy(c => c.SpeakerId)
                .Where(g => !taken.Contains(g.Key))
                .OrderByDescending(g => g.Sum(c => c.Words))
                .ThenBy(g => g.Key)
                .Take(FillUpTo - result.Count)
                .Select(g => g.Key);
            Add(most, false);
        }

        return result;
    }

    private static IEnumerable<SpeakerRow> Ordered(IEnumerable<int> ids, IReadOnlyDictionary<int, SpeakerRow> speakers) =>
        ids.Distinct()
            .Where(speakers.ContainsKey)
            .Select(id => speakers[id])
            .OrderBy(s => s.ColorRank ?? -1)
            .ThenBy(s => s.Id);

    private static bool IsOneWord(string name) => name.Length > 0 && name.All(c => char.IsLetter(c) || c == '-');

    private static HashSet<string> Words(string text)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var start = -1;

        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && (char.IsLetter(text[i]) || text[i] == '-'))
            {
                start = start < 0 ? i : start;
            }
            else if (start >= 0)
            {
                words.Add(text[start..i]);
                start = -1;
            }
        }

        return words;
    }
}
