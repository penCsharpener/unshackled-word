using System.Globalization;
using System.Text.RegularExpressions;

namespace UnshackledWord.Infrastructure.Seed.Speakers;

/// <summary>The address of one word of a run item and the hash of the STEP word.</summary>
public sealed record SpeakerSeedWord(int LxxRefId, int Position, short Occurrence, string WordHash)
{
    public (int LxxRefId, int Position, short Occurrence) Key => (LxxRefId, Position, Occurrence);
}

/// <summary>The three files of the own speaker layer (roadmap 0041.9).</summary>
public sealed record SpeakerTagSeedData(
    IReadOnlyList<SpeakerTagSeedLine> Tags,
    IReadOnlyList<SpeakerRunItemSeedLine> Items,
    IReadOnlyList<SpeakerSeedLine> AppSpeakers)
{
    public bool IsEmpty => Tags.Count == 0 && Items.Count == 0 && AppSpeakers.Count == 0;
}

/// <summary>Format and checks of the files of the own speaker layer, pure.</summary>
public static partial class SpeakerTagSeedFiles
{
    private const int MaxProblems = 20;

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<SpeakerTagSeedLine> lines) => SeedCsv.Serialize<SpeakerTagSeedLine, SpeakerTagSeedLineMap>(lines);

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<SpeakerRunItemSeedLine> lines) =>
        SeedCsv.Serialize<SpeakerRunItemSeedLine, SpeakerRunItemSeedLineMap>(lines);

    public static (byte[] Bytes, string Sha256) Serialize(IEnumerable<SpeakerSeedLine> lines) => SeedCsv.Serialize<SpeakerSeedLine, SpeakerSeedLineMap>(lines);

    public static List<SpeakerTagSeedLine> ParseTags(byte[] bytes) => SeedCsv.Read<SpeakerTagSeedLine, SpeakerTagSeedLineMap>(bytes);

    public static List<SpeakerRunItemSeedLine> ParseItems(byte[] bytes) => SeedCsv.Read<SpeakerRunItemSeedLine, SpeakerRunItemSeedLineMap>(bytes);

    public static List<SpeakerSeedLine> ParseAppSpeakers(byte[] bytes) => SeedCsv.Read<SpeakerSeedLine, SpeakerSeedLineMap>(bytes);

    public static string FormatWords(IEnumerable<SpeakerSeedWord> words) =>
        string.Join(' ', words.Select(w => FormattableString.Invariant($"{w.LxxRefId}.{w.Position}.{w.Occurrence}.{w.WordHash}")));

    /// <summary>Null when the field is not a list of word addresses.</summary>
    public static List<SpeakerSeedWord>? ParseWords(string field)
    {
        var words = new List<SpeakerSeedWord>();
        foreach (var token in (field ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = token.Split('.');
            if (parts.Length != 4 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var refId)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                || !short.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var occurrence) || !IsHash(parts[3]))
            {
                return null;
            }

            words.Add(new SpeakerSeedWord(refId, position, occurrence, parts[3]));
        }

        return words.Count == 0 ? null : words;
    }

    /// <summary>Throws with every problem (at most <see cref="MaxProblems"/> named), so that nothing is written from a broken file.</summary>
    public static void Validate(SpeakerTagSeedData data)
    {
        var problems = new List<string>();

        foreach (var (line, number) in data.Tags.Select((l, i) => (l, i + 2)))
        {
            if (!IsRefId(line.LxxRefId) || line.Position < 0 || line.Occurrence < 0 || !IsHash(line.WordHash) || line.Status is not ("confirmed" or "proposed")
                || line.Source is not ("human" or "ai") || (line.Speaker.Length > 0 && !IsKey(line.Speaker)))
            {
                problems.Add($"tags.csv line {number}: invalid value");
            }
        }

        problems.AddRange(data.Tags.GroupBy(l => (l.LxxRefId, l.Position, l.Occurrence, l.Status)).Where(g => g.Count() > 1)
            .Select(g => FormattableString.Invariant($"tags.csv: {g.Key.LxxRefId}.{g.Key.Position}.{g.Key.Occurrence} {g.Key.Status} twice")));

        var pending = new HashSet<(int, int, short)>();
        foreach (var (line, number) in data.Items.Select((l, i) => (l, i + 2)))
        {
            var proposal = line.Kind is "speaker" or "narrator";
            var words = ParseWords(line.Words);
            if (line.BibleBookId is < 1 or > 66 || line.Chapter is < 1 or > 150 || (!proposal && line.Kind is not ("unknown" or "invalid"))
                || (line.Kind == "speaker") != (line.Speaker.Length > 0) || (line.Speaker.Length > 0 && !IsKey(line.Speaker))
                || (proposal ? line.State is not ("pending" or "accepted" or "changed" or "rejected") : line.State.Length > 0)
                || (line.FinalSpeaker.Length > 0 && (line.State != "changed" || !IsKey(line.FinalSpeaker)))
                || line.Confidence is not ("" or "high" or "low") || line.Name.Length > 80 || line.Reason.Length > 200
                || words is null || words.Select(w => w.Key).Distinct().Count() != words.Count)
            {
                problems.Add($"run-items.csv line {number}: invalid value");
            }
            else if (line.State == "pending" && words.Any(w => !pending.Add(w.Key)))
            {
                problems.Add($"run-items.csv line {number}: a word of this line is in another pending line");
            }
        }

        foreach (var (line, number) in data.AppSpeakers.Select((l, i) => (l, i + 2)))
        {
            if (!IsKey(line.Key) || string.IsNullOrWhiteSpace(line.NameDe) || string.IsNullOrWhiteSpace(line.NameEn) || line.NameDe.Length > 120
                || line.NameEn.Length > 120 || line.ColorRank < 0)
            {
                problems.Add($"app-speakers.csv line {number}: invalid value");
            }
        }

        problems.AddRange(data.AppSpeakers.GroupBy(s => s.Key).Where(g => g.Count() > 1).Select(g => $"app-speakers.csv: key '{g.Key}' twice"));
        problems.AddRange(data.AppSpeakers.Where(s => s.ColorRank is not null).GroupBy(s => s.ColorRank).Where(g => g.Count() > 1)
            .Select(g => FormattableString.Invariant($"app-speakers.csv: colour rank {g.Key} twice")));

        if (problems.Count > 0)
        {
            throw new InvalidDataException($"The speaker seed has {problems.Count} problem(s): {string.Join("; ", problems.Take(MaxProblems))}");
        }
    }

    private static bool IsRefId(int refId) => refId is >= 1_000_000 and < 67_000_000;

    private static bool IsHash(string value) => HashPattern().IsMatch(value ?? string.Empty);

    private static bool IsKey(string value) => KeyPattern().IsMatch(value);

    [GeneratedRegex("^[0-9a-f]{8}$")]
    private static partial Regex HashPattern();

    [GeneratedRegex("^[a-z0-9-]{1,80}$")]
    private static partial Regex KeyPattern();
}
