using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.Revision;
using UnshackledWord.Domain.Models.BibleStructure;

namespace UnshackledWord.Application.Features.Speakers;

/// <summary>A German word that does not show what its linked original words show.</summary>
public sealed record SpeakerGermanFinding(int BibleBookId, SpeakerGermanCase Case, SpeakerGermanDetail Word);

/// <summary>Septuagint words of one verse by <see cref="SpeakerLxxCase"/>.</summary>
public sealed record SpeakerLxxVerseCount(int HebRefId, IReadOnlyDictionary<SpeakerLxxCase, int> Cases);

public sealed class SpeakerConsistencyReport
{
    /// <summary>German words per testament (true = Old).</summary>
    public Dictionary<bool, int> GermanWords { get; } = new();

    public Dictionary<bool, int> GermanColoured { get; } = new();
    public List<SpeakerGermanFinding> German { get; } = [];

    /// <summary>Every coloured German word (verse, position, speaker), to compare two runs.</summary>
    public List<(int HebRefId, int Position, string Text, int SpeakerId)> Coloured { get; } = [];

    /// <summary>With the links readers see.</summary>
    public List<SpeakerLxxVerseCount> Lxx { get; } = [];

    /// <summary>As <see cref="Lxx"/> if every proposed link were confirmed, in total.</summary>
    public Dictionary<SpeakerLxxCase, int> LxxWithProposed { get; } = new();

    public Dictionary<int, SpeakerRow> Speakers { get; } = new();
}

/// <summary>
/// Compares over the whole Bible the speaker colours of the German words and of the Septuagint with those of the original words (roadmap 0041.5g). Reads only.
/// </summary>
public sealed class SpeakerConsistencyService
{
    private readonly ISpeakerChapterReadService _chapters;
    private readonly ISpeakerChapterRepository _speakers;
    private readonly ILxxReadRepository _lxx;

    public SpeakerConsistencyService(ISpeakerChapterReadService chapters, ISpeakerChapterRepository speakers, ILxxReadRepository lxx)
    {
        _chapters = chapters;
        _speakers = speakers;
        _lxx = lxx;
    }

    public async Task<SpeakerConsistencyReport> RunAsync(int level, CancellationToken token = default)
    {
        var report = new SpeakerConsistencyReport();
        var ids = new HashSet<int>();
        foreach (var (bookId, book) in BibleBook.AllBooks.Where(b => b.Key is >= 1 and <= 66).OrderBy(b => b.Key))
        {
            for (var chapter = 1; chapter <= book.VersesPerChapterHeb.Length; chapter++)
            {
                var words = await _chapters.GetWordsAsync(bookId, chapter, level, token);
                AddGerman(report, bookId, words, ids);
                if (RevisionSql.IsHebrew(bookId))
                {
                    await AddLxxAsync(report, bookId, chapter, words, token);
                }
            }
        }

        foreach (var speaker in await _speakers.GetSpeakersAsync(ids, token))
        {
            report.Speakers[speaker.Id] = speaker;
        }

        return report;
    }

    private static void AddGerman(SpeakerConsistencyReport report, int bookId, SpeakerChapterWords words, HashSet<int> ids)
    {
        var old = RevisionSql.IsHebrew(bookId);
        foreach (var word in words.German)
        {
            report.GermanWords[old] = report.GermanWords.GetValueOrDefault(old) + 1;
            if (word.Value?.SpeakerId is { } speaker)
            {
                ids.Add(speaker);
                report.GermanColoured[old] = report.GermanColoured.GetValueOrDefault(old) + 1;
                report.Coloured.Add((word.HebRefId, word.Position, word.Text, speaker));
            }

            var linked = word.Linked.Select(w => w.Value?.SpeakerId).ToList();
            var found = SpeakerConsistency.German(word.Value?.SpeakerId, linked);
            if (found != SpeakerGermanCase.Consistent)
            {
                ids.UnionWith(linked.OfType<int>());
                report.German.Add(new SpeakerGermanFinding(bookId, found, word));
            }
        }
    }

    private async Task AddLxxAsync(SpeakerConsistencyReport report, int bookId, int chapter, SpeakerChapterWords words, CancellationToken token)
    {
        var (from, to) = RevisionSql.ChapterRange(bookId, chapter);
        var rows = await _lxx.GetByHebRangeAsync(from, to, token);
        var seen = LxxChapterReadService.Build(bookId, chapter, rows);
        var all = LxxChapterReadService.Build(bookId, chapter, rows, includeProposed: true);
        foreach (var verse in seen.Verses)
        {
            var cases = verse.Units.SelectMany(u => u.Words)
                .GroupBy(w => SpeakerConsistency.Lxx(w.HebrewWordIds ?? [], words.Originals).Case)
                .ToDictionary(g => g.Key, g => g.Count());
            if (cases.Count > 0)
            {
                report.Lxx.Add(new SpeakerLxxVerseCount(verse.HebRefId, cases));
            }
        }

        foreach (var word in all.Verses.SelectMany(v => v.Units).SelectMany(u => u.Words))
        {
            var found = SpeakerConsistency.Lxx(word.HebrewWordIds ?? [], words.Originals).Case;
            report.LxxWithProposed[found] = report.LxxWithProposed.GetValueOrDefault(found) + 1;
        }
    }
}
