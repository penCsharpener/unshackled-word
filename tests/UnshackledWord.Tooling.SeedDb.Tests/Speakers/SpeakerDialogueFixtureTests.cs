using System.Globalization;
using System.Text;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Seeding.Speakers;

namespace UnshackledWord.Tooling.SeedDb.Tests.Speakers;

/// <summary>
/// The hand-checked speeches of roadmap 0041.3b (<c>Fixtures/dialogue-speeches.csv</c>, our own CC0 judgement: verse, word positions, speaker keys and
/// which part of the measurement the speech belonged to) against the rules on the downloaded source. Runs only where the download is cached in
/// <c>temp/SeedData/Speakers</c>: the source is not part of the repository. The words of the source stand in for the STEP words, so verses counted
/// differently in the original (two in Daniel) are not found.
/// </summary>
public class SpeakerDialogueFixtureTests
{
    private sealed record Speech(SpeakerVerse Start, int From, SpeakerVerse End, int To, string[] Speakers);

    [Fact]
    public void No_hand_checked_speech_gets_a_wrong_speaker()
    {
        var root = Root();
        var source = Path.Combine(root, "temp", "SeedData", "Speakers");
        Assert.SkipUnless(File.Exists(Path.Combine(source, "alignment-quotations-clear.tsv")), "The speaker files are not downloaded.");

        var keys = File.ReadLines(Path.Combine(root, "assets", "seed", "speakers", "speakers.csv")).Skip(1).Select(l => l.Split(',')[0]).ToList();
        var ids = Csv(Path.Combine(root, "assets", "seed", "speakers", "source-names.csv")).Skip(1)
            .ToDictionary(c => c[0], c => keys.IndexOf(c[1]) + 1, StringComparer.Ordinal);
        var words = SpeakerSourceReader.ReadWords(File.OpenText(Path.Combine(source, "alignment-quotations-clear.tsv")));
        var spans = SpeakerSourceReader.ReadSpans(File.OpenText(Path.Combine(source, "Clear-Aligned-Projections.tsv")));
        var glyssen = SpeakerSourceReader.ReadGlyssen(File.OpenText(Path.Combine(source, "CharacterVerse.txt")));
        var errors = new SortedSet<string>();
        var (ranges, _) = SpeakerSpanResolver.Resolve(words, spans);
        var books = SpeakerAssigner.BuildWords(words, ranges, ids, errors);
        var single = SpeakerAssigner.SingleSpeakers(glyssen, ids, errors);
        var rule = new SpeakerDialogueRule(glyssen, ids);

        var values = new Dictionary<(int LxxRefId, int Position), string?>();
        foreach (var (bookId, list) in books)
        {
            var next = 0;
            var step = list.GroupBy(w => w.Verse)
                .SelectMany(v => v.Select((w, i) => new SpeakerStepWord(++next, bookId * 1_000_000 + v.Key.Chapter * 1000 + v.Key.Verse, i + 1, 0,
                    v.Key.Chapter, v.Key.Verse, w.Text)))
                .ToList();
            foreach (var row in SpeakerAssigner.AssignBook(bookId, list, step, single, rule).Rows)
            {
                values[(row.LxxRefId, row.Position)] = row.SpeakerId is { } id ? keys[id - 1] : null;
            }
        }

        using var stream = typeof(SpeakerDialogueFixtureTests).Assembly.GetManifestResourceStream("dialogue-speeches.csv")!;
        var speeches = new StreamReader(stream, Encoding.UTF8).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(l => l.Trim().Split(','))
            .Select(c => new Speech(SpeakerSourceReader.ParseVerse(c[0]), int.Parse(c[1], CultureInfo.InvariantCulture), SpeakerSourceReader.ParseVerse(c[2]),
                int.Parse(c[3], CultureInfo.InvariantCulture), c[4].Split('|')))
            .ToList();

        var wrong = new List<string>();
        var right = 0;
        foreach (var speech in speeches)
        {
            var found = values
                .Where(v => IsIn(v.Key.LxxRefId, v.Key.Position, speech))
                .GroupBy(v => v.Value)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefault();
            if (found is null)
            {
                continue;
            }

            if (speech.Speakers.Contains(found))
            {
                right++;
            }
            else
            {
                wrong.Add($"{speech.Start} from word {speech.From}: {found}, expected {string.Join(" or ", speech.Speakers)}");
            }
        }

        speeches.Count.ShouldBeGreaterThan(200);
        wrong.ShouldBeEmpty();
        // opening everything would pass the line above
        right.ShouldBeGreaterThanOrEqualTo(120);
    }

    private static bool IsIn(int lxxRefId, int position, Speech speech)
    {
        var from = RefId(speech.Start);
        var to = RefId(speech.End);
        return lxxRefId >= from && lxxRefId <= to && (lxxRefId > from || position >= speech.From) && (lxxRefId < to || position <= speech.To);
    }

    private static int RefId(SpeakerVerse verse) => verse.BibleBookId * 1_000_000 + verse.Chapter * 1000 + verse.Verse;

    /// <summary>The first two cells of each line; a cell in quotes may hold commas.</summary>
    private static IEnumerable<string[]> Csv(string path) => File.ReadLines(path).Select(line =>
    {
        if (!line.StartsWith('"'))
        {
            return line.Split(',');
        }

        var end = line.LastIndexOf('"');
        return [line[1..end].Replace("\"\"", "\""), line[(end + 2)..]];
    });

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "UnshackledWord.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Repository root not found.");
        }

        return directory.FullName;
    }
}
