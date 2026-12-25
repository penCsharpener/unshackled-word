using System.Diagnostics;
using UnshackledWord.Application.Features.Macula;

namespace UnshackledWord.Seeding.Macula;

/// <summary>Alignment counts of one book: MACULA words (Hebrew: words, not morphemes) and STEP words, and how many of each found a counterpart.</summary>
public sealed record MaculaAlignmentBook(int BibleBookId, string Code, int MaculaWords, int MaculaAligned, int StepWords, int StepAligned)
{
    public double MaculaRate => MaculaWords == 0 ? 0 : 100.0 * MaculaAligned / MaculaWords;

    public double StepRate => StepWords == 0 ? 0 : 100.0 * StepAligned / StepWords;
}

/// <summary>The alignment of one language, per book.</summary>
public sealed record MaculaAlignmentReport(string Language, IReadOnlyList<MaculaAlignmentBook> Books)
{
    public int MaculaWords => Books.Sum(b => b.MaculaWords);

    public int MaculaAligned => Books.Sum(b => b.MaculaAligned);

    public int StepWords => Books.Sum(b => b.StepWords);

    public int StepAligned => Books.Sum(b => b.StepAligned);

    public double MaculaRate => MaculaWords == 0 ? 0 : 100.0 * MaculaAligned / MaculaWords;

    public double StepRate => StepWords == 0 ? 0 : 100.0 * StepAligned / StepWords;
}

/// <summary>
/// Computes <c>StepWordId</c> of the MACULA tokens (roadmap 0033.4): per book it reads the tokens and the STEP words, aligns verse by verse with
/// <see cref="MaculaStepAligner"/> and writes only the rows whose value changes, so a repeated run on unchanged data writes nothing. Called by the MACULA
/// import (after the raw load, or alone when the tokens are up to date), after every STEP word import and by the SeedDb verb <c>syntax-check</c>. One book at a time is in memory.
/// </summary>
public sealed class MaculaAlignmentService
{
    private static readonly (string Language, int FirstBook, int LastBook)[] Corpora =
    [
        (MaculaLanguages.Greek, 40, 66),
        (MaculaLanguages.Hebrew, 1, 39),
    ];

    private readonly IMaculaTokenRepository _repository;
    private readonly ILogger<MaculaAlignmentService> _logger;

    public MaculaAlignmentService(IMaculaTokenRepository repository, ILogger<MaculaAlignmentService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    /// <summary>Aligns every language that has tokens; a language without tokens is skipped (no entry in the result).</summary>
    public async Task<IReadOnlyList<MaculaAlignmentReport>> AlignAllAsync(CancellationToken token = default)
    {
        var reports = new List<MaculaAlignmentReport>();
        foreach (var (language, _, _) in Corpora)
        {
            if (await _repository.HasTokensAsync(language, token))
            {
                reports.Add(await AlignAsync(language, token));
            }
        }

        return reports;
    }

    public async Task<MaculaAlignmentReport> AlignAsync(string language, CancellationToken token = default)
    {
        var (_, first, last) = Corpora.Single(c => c.Language == language);
        var hebrew = language == MaculaLanguages.Hebrew;
        var watch = Stopwatch.StartNew();
        var books = new List<MaculaAlignmentBook>();
        var written = 0;
        for (var bookId = first; bookId <= last; bookId++)
        {
            token.ThrowIfCancellationRequested();
            var tokens = await _repository.GetAlignmentTokensAsync(language, bookId, token);
            var stepWords = await _repository.GetStepWordsAsync(language, bookId, token);
            var (book, tokenIds, stepIds) = AlignBook(bookId, tokens, stepWords, hebrew);
            written += await _repository.SetStepWordIdsAsync(language, tokenIds, stepIds, token);
            books.Add(book);
        }

        var report = new MaculaAlignmentReport(language, books);
        _logger.LogInformation("MACULA {Language} aligned in {Seconds:0.0} s: {Aligned} of {Words} words ({Rate:0.0} %), {Step} of {StepWords} STEP words ({StepRate:0.0} %), {Written} token rows written",
            language, watch.Elapsed.TotalSeconds, report.MaculaAligned, report.MaculaWords, report.MaculaRate, report.StepAligned, report.StepWords, report.StepRate, written);
        return report;
    }

    /// <summary>Aligns one book (pure): the counts and, for every token in <paramref name="tokens"/> order, its STEP word id.</summary>
    public static (MaculaAlignmentBook Book, List<string> TokenIds, List<int?> StepWordIds) AlignBook(
        int bookId, IReadOnlyList<MaculaAlignToken> tokens, IReadOnlyList<StepAlignWord> stepWords, bool hebrew)
    {
        var stepByVerse = stepWords.GroupBy(w => (w.Chapter, w.Verse)).ToDictionary(g => g.Key, g => g.ToList());
        var tokenIds = new List<string>(tokens.Count);
        var stepIds = new List<int?>(tokens.Count);
        var maculaWords = 0;
        var maculaAligned = 0;
        var stepAligned = new HashSet<int>();

        foreach (var verse in tokens.GroupBy(t => (t.Chapter, t.Verse)))
        {
            var words = MaculaStepAligner.GroupWords(verse);
            var candidates = stepByVerse.TryGetValue(verse.Key, out var found) ? found : [];
            var alignment = MaculaStepAligner.AlignVerse(words, candidates, hebrew);
            for (var i = 0; i < words.Count; i++)
            {
                maculaWords++;
                var stepId = alignment.StepWordIds[i];
                if (stepId is not null)
                {
                    maculaAligned++;
                    stepAligned.Add(stepId.Value);
                }

                foreach (var id in words[i].TokenIds)
                {
                    tokenIds.Add(id);
                    stepIds.Add(stepId);
                }
            }
        }

        var book = new MaculaAlignmentBook(bookId, MaculaBookCodes.GetCode(bookId), maculaWords, maculaAligned, stepWords.Count, stepAligned.Count);
        return (book, tokenIds, stepIds);
    }
}
