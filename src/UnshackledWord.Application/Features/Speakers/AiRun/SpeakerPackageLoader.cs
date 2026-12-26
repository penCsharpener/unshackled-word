using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Application.Repositories;

namespace UnshackledWord.Application.Features.Speakers.AiRun;

/// <summary>
/// One passage to build. The calibration gives <paramref name="Withhold"/>, which picks from the verses of the package the words that show
/// <c>[open]</c>, and <paramref name="NamedSpeakerIds"/>.
/// </summary>
public sealed record SpeakerPackageRequest(
    SpeakerRunPassage Passage,
    Func<IReadOnlyList<SpeakerPackageVerse>, IReadOnlySet<SpeakerWordRef>>? Withhold = null,
    IReadOnlyList<int>? NamedSpeakerIds = null);

/// <summary>Reads fresh data for passages, <see cref="ChunkSize"/> at a time, and builds their tasks (roadmap 0041.8a).</summary>
public sealed class SpeakerPackageLoader
{
    public const int ChunkSize = 100;

    private readonly ISpeakerRunDataRepository _data;
    private readonly IVerseMappingRepository _originals;
    private readonly ISpeakerChapterRepository _values;

    public SpeakerPackageLoader(ISpeakerRunDataRepository data, IVerseMappingRepository originals, ISpeakerChapterRepository values)
    {
        _data = data;
        _originals = originals;
        _values = values;
    }

    /// <summary>One entry per request in order; null when no word of the passage is asked any more.</summary>
    public async Task<IReadOnlyList<SpeakerPackageTask?>> LoadAsync(IReadOnlyList<SpeakerPackageRequest> requests, string selection, bool askAgain,
        CancellationToken token = default)
    {
        var speakers = (await _data.GetSpeakersAsync(token)).ToDictionary(s => s.Id);
        var bookVerses = new Dictionary<int, List<int>>();
        var bookCounts = new Dictionary<int, IReadOnlyList<SpeakerChapterCount>>();
        var tasks = new List<SpeakerPackageTask?>(requests.Count);

        foreach (var chunk in requests.Chunk(ChunkSize))
        {
            var wanted = new List<List<int>>();

            foreach (var request in chunk)
            {
                var book = request.Passage.BibleBookId;
                if (!bookVerses.TryGetValue(book, out var all))
                {
                    bookVerses[book] = all = (await _data.GetVersesAsync(book * 1_000_000, book * 1_000_000 + 999_999, token)).ToList();
                    bookCounts[book] = await _data.GetChapterSpeakersAsync(book, token);
                }

                wanted.Add(WithContext(all, request.Passage));
            }

            var verses = await ReadVersesAsync(wanted.SelectMany(v => v).Distinct().Order().ToList(), token);
            var answered = await _data.GetAnsweredWordsAsync(verses.Values.SelectMany(v => v.Words).Select(w => w.LxxRefId).Distinct().ToList(), token);
            var answeredRefs = answered.Select(Ref).ToHashSet();
            var pending = answered.Where(a => a.Pending).Select(Ref).ToHashSet();

            for (var i = 0; i < chunk.Length; i++)
            {
                var request = chunk[i];
                var own = wanted[i].Select(id => verses[id]).ToList();
                tasks.Add(SpeakerPackage.BuildTask(new SpeakerPackageInput(request.Passage, selection, askAgain, own, answeredRefs, pending, speakers,
                    bookCounts[request.Passage.BibleBookId], request.Withhold?.Invoke(own), request.NamedSpeakerIds)));
            }
        }

        return tasks;
    }

    private static SpeakerWordRef Ref(SpeakerAnsweredWordRow row) => new(row.LxxRefId, row.Position, row.Occurrence);

    /// <summary>The verses of the passage and <see cref="SpeakerPackage.ContextVerses"/> before and after, also across a chapter border.</summary>
    private static List<int> WithContext(List<int> bookVerses, SpeakerRunPassage passage)
    {
        var first = bookVerses.FindIndex(id => id >= passage.FromHebRefId);
        var last = bookVerses.FindLastIndex(id => id <= passage.ToHebRefId);

        if (first < 0 || last < first)
        {
            return [];
        }

        var from = Math.Max(0, first - SpeakerPackage.ContextVerses);
        var to = Math.Min(bookVerses.Count - 1, last + SpeakerPackage.ContextVerses);

        return bookVerses.GetRange(from, to - from + 1);
    }

    private async Task<Dictionary<int, SpeakerPackageVerse>> ReadVersesAsync(IReadOnlyList<int> hebRefIds, CancellationToken token)
    {
        var words = new Dictionary<int, List<SpeakerStepValueRow>>();

        foreach (var testament in hebRefIds.GroupBy(id => RevisionSql.IsHebrew(id / 1_000_000)))
        {
            var originals = await _originals.GetOriginalWordsOfVersesAsync(testament.Key, testament.ToList(), token);
            var values = (await _values.GetStepValuesAsync(testament.Key, originals.Select(o => o.Id).ToList(), token)).ToDictionary(v => v.StepWordId);

            foreach (var verse in originals.GroupBy(o => o.HebRefId))
            {
                // two STEP verses in one reader verse follow each other; two words at one position stay in id order
                words[verse.Key] = verse.Select(o => values[o.Id]).OrderBy(v => v.LxxRefId).ThenBy(v => v.Position).ThenBy(v => v.StepWordId).ToList();
            }
        }

        var german = (await _data.GetGermanWordsAsync(hebRefIds, token)).ToLookup(w => w.HebRefId, w => w.Text);

        return hebRefIds.ToDictionary(id => id, id => new SpeakerPackageVerse(id, words.GetValueOrDefault(id) ?? [], string.Join(' ', german[id])));
    }
}
