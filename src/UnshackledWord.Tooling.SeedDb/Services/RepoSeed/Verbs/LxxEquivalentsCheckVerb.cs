using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Services.RepoSeed.Verbs;

/// <summary>
/// <c>lxx-equivalents-check</c> (roadmap 0043.2): runs <see cref="LxxEquivalentMatcher"/> over the pinned MACULA Hebrew TSV and the database and
/// writes four reports to <c>temp/lxx/</c>: totals per book and level, the Strong's differences against our LXX tags, the <c>word</c> matches that differ
/// from our confirmed links (0043.7), and 200 random <c>word</c> matches (fixed seed) to judge by hand. Writes nothing to the database. Needs MACULA aligned with STEP and the LXX text. A sample file with
/// filled verdicts is never overwritten; the new one goes to <c>…sample.new.tsv</c>. Exit code 0, 1 when tokens or LXX words are missing.
/// </summary>
public sealed class LxxEquivalentsCheckVerb : ISeedVerb
{
    private const int SampleSize = 200;
    private const int SampleSeed = 43;

    private static readonly HashSet<string> ContentClasses = new(StringComparer.Ordinal) { "noun", "verb", "adj", "adv", "num" };

    private readonly MaculaDownloader _downloader;
    private readonly ILxxEquivalentRepository _repository;
    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<LxxEquivalentsCheckVerb> _logger;

    public LxxEquivalentsCheckVerb(MaculaDownloader downloader, ILxxEquivalentRepository repository, IFileService fileService, IOptions<AppSettings> options,
        ILogger<LxxEquivalentsCheckVerb> logger)
    {
        _downloader = downloader;
        _repository = repository;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public string Name => "lxx-equivalents-check";

    public async Task<int> RunAsync(VerbArguments arguments, CancellationToken token)
    {
        var stepWords = await _repository.GetTokenStepWordsAsync(token);
        var words = await _repository.GetWordsAsync(token);
        if (stepWords.Count == 0 || words.Count == 0)
        {
            _logger.LogError("Aligned MACULA tokens or LXX words are missing. Run the steps macula and lxx-text first.");
            return 1;
        }

        var files = await _downloader.DownloadAsync(includeNodes: false, token);
        var tsvPath = files.Single(f => f.Language == MaculaLanguages.Hebrew).TsvPath;
        List<MaculaToken> tokens;
        using (var reader = new StreamReader(tsvPath, Encoding.UTF8))
        {
            tokens = MaculaTsvParser.ParseHebrew(reader).ToList();
        }

        var cells = tokens
            .Select(t => new LxxEquivalentCell(t.Id, stepWords.TryGetValue(t.Id, out var word) ? word.LxxRefId : null, t.Greek,
                t.Class == LxxEquivalentMatcher.HebrewArticleClass))
            .ToList();
        var results = LxxEquivalentMatcher
            .Match(cells, words.Select(w => new LxxEquivalentWord(w.LxxWordId, w.LxxRefId, w.TextForm, w.Greek)).ToList())
            .ToDictionary(r => r.TokenId, StringComparer.Ordinal);

        var tbesg = await _repository.GetTbesgNumbersAsync(token);
        var tags = await _repository.GetTagStrongsAsync(token);

        var directory = _fileService.Combine(_options.SolutionTempPath, "lxx");
        _fileService.CreateDirectoryIfNotExists(directory);

        await WriteAsync(directory, "lxx-equivalents-totals.tsv", Totals(tokens, results), token);
        await WriteAsync(directory, "lxx-equivalents-strongs.tsv", StrongsDifferences(tokens, results, tags, tbesg), token);
        await WriteAsync(directory, "lxx-equivalents-links.tsv", LinkDifferences(tokens, results, stepWords, words, await _repository.GetConfirmedHebrewWordsAsync(token)), token);
        await WriteSampleAsync(directory, Sample(tokens, results, words), token);
        return 0;
    }

    private string Totals(List<MaculaToken> tokens, Dictionary<string, LxxEquivalentResult> results)
    {
        var total = new Counts();
        var books = new SortedDictionary<int, Counts>();
        foreach (var word in tokens.GroupBy(t => (t.BibleBookId, t.Chapter, t.Verse, t.WordNo)))
        {
            if (!books.TryGetValue(word.Key.BibleBookId, out var book))
            {
                books[word.Key.BibleBookId] = book = new Counts();
            }

            foreach (var counts in new[] { book, total })
            {
                counts.Words++;
                LxxEquivalentOutcome? content = null;
                var hasCell = false;
                foreach (var token in word)
                {
                    var outcome = results[token.Id].Outcome;
                    counts.Morphemes++;
                    counts.WithGreek += token.Greek.Length > 0 ? 1 : 0;
                    counts.WithStrongs += token.GreekStrongs.Length > 0 ? 1 : 0;
                    counts.Outcomes[(int)outcome]++;
                    hasCell |= token.Greek.Length > 0;
                    if (ContentClasses.Contains(token.Class) && (content is null || outcome > content))
                    {
                        content = outcome;
                    }
                }

                counts.WordsWithGreek += hasCell ? 1 : 0;
                counts.ContentWords += content is null ? 0 : 1;
                counts.ContentWord += content == LxxEquivalentOutcome.Word ? 1 : 0;
                counts.ContentForm += content == LxxEquivalentOutcome.Form ? 1 : 0;
            }
        }

        var tsv = new StringBuilder("BibleBookId\tBook\tMorphemes\tWithGreek\tWithGreekStrong\tWords\tWordsWithGreek\tNoCell\tNoVerse\tMissing\tAmbiguous\tArticle\tForm\tWord\tContentWords\tContentWord\tContentForm\n");
        void Row(string id, string code, Counts c)
            => tsv.Append(CultureInfo.InvariantCulture, $"{id}\t{code}\t{c.Morphemes}\t{c.WithGreek}\t{c.WithStrongs}\t{c.Words}\t{c.WordsWithGreek}\t{string.Join('\t', c.Outcomes)}\t{c.ContentWords}\t{c.ContentWord}\t{c.ContentForm}\n");

        foreach (var (bookId, counts) in books)
        {
            Row(bookId.ToString(CultureInfo.InvariantCulture), MaculaBookCodes.GetCode(bookId), counts);
        }

        Row("", "Total", total);
        _logger.LogInformation(
            "{Morphemes} morphemes, {WithGreek} with greek, {WithStrongs} with greekstrong; {Words} words, {WordsWithGreek} with a greek cell",
            total.Morphemes, total.WithGreek, total.WithStrongs, total.Words, total.WordsWithGreek);
        _logger.LogInformation("Cells: {Word} word, {Form} form, {Article} foreign article, {Ambiguous} ambiguous, {Missing} missing, {NoVerse} without verse, {NoCell} without a word",
            total.Outcomes[(int)LxxEquivalentOutcome.Word], total.Outcomes[(int)LxxEquivalentOutcome.Form],
            total.Outcomes[(int)LxxEquivalentOutcome.Article], total.Outcomes[(int)LxxEquivalentOutcome.Ambiguous],
            total.Outcomes[(int)LxxEquivalentOutcome.Missing], total.Outcomes[(int)LxxEquivalentOutcome.NoVerse], total.Outcomes[(int)LxxEquivalentOutcome.NoCell]);
        _logger.LogInformation("Content words: {Words}, {Word} word, {Form} form", total.ContentWords, total.ContentWord, total.ContentForm);
        return tsv.ToString();
    }

    /// <summary>Word matches of tagged LXX words with a different number, grouped by the two numbers; the raw source number is compared.</summary>
    private string StrongsDifferences(List<MaculaToken> tokens, Dictionary<string, LxxEquivalentResult> results, IReadOnlyDictionary<int, string> tags,
        IReadOnlyList<TbesgNumber> tbesg)
    {
        var lexicon = tbesg.GroupBy(n => n.Number).ToDictionary(g => g.Key, g => g.First());
        var numbers = lexicon.Keys.ToHashSet();
        var differences = new Dictionary<(int Source, int Tag), (int Count, string Example)>();
        int comparable = 0, sameRaw = 0, sameMapped = 0, unknown = 0, resolved = 0;
        foreach (var token in tokens)
        {
            var result = results[token.Id];
            if (result.Form is null || !int.TryParse(token.GreekStrongs, NumberStyles.None, CultureInfo.InvariantCulture, out var source))
            {
                continue;
            }

            var mapped = LxxStrongsFormNumbers.Resolve(token.GreekStrongs, numbers);
            unknown += mapped is null ? 1 : 0;
            resolved += mapped is null ? 0 : 1;
            if (result.LxxWordId is not int wordId || !tags.TryGetValue(wordId, out var tag))
            {
                continue;
            }

            var tagNumber = int.Parse(tag.AsSpan(1, 4), CultureInfo.InvariantCulture);
            comparable++;
            sameMapped += mapped is not null && int.Parse(mapped.AsSpan(1), CultureInfo.InvariantCulture) == tagNumber ? 1 : 0;
            if (source == tagNumber)
            {
                sameRaw++;
                continue;
            }

            differences[(source, tagNumber)] = differences.TryGetValue((source, tagNumber), out var d)
                ? (d.Count + 1, d.Example)
                : (1, string.Create(CultureInfo.InvariantCulture, $"{token.Id} {result.Form}"));
        }

        _logger.LogInformation("Strong's: {Comparable} comparable words, {SameRaw} same number, {SameMapped} same after the form table; {Unknown} of {All} results without a number",
            comparable, sameRaw, sameMapped, unknown, unknown + resolved);

        var tsv = new StringBuilder("Source\tSourceLemma\tSourceNote\tTag\tTagLemma\tCount\tMapped\tExample\n");
        foreach (var ((source, tag), (count, example)) in differences.OrderByDescending(d => d.Value.Count).ThenBy(d => d.Key.Source).ThenBy(d => d.Key.Tag))
        {
            var from = lexicon.GetValueOrDefault(source);
            var mapped = LxxStrongsFormNumbers.Resolve(source.ToString(CultureInfo.InvariantCulture), numbers);
            tsv.Append(CultureInfo.InvariantCulture, $"{source}\t{from?.Lemma}\t{from?.Note}\t{tag}\t{lexicon.GetValueOrDefault(tag)?.Lemma}\t{count}\t{mapped}\t{example}\n");
        }

        return tsv.ToString();
    }

    /// <summary>Word matches of LXX words whose confirmed links lead elsewhere; the rule of the badge on <c>/edit/lxx</c>.</summary>
    private string LinkDifferences(List<MaculaToken> tokens, Dictionary<string, LxxEquivalentResult> results, IReadOnlyDictionary<string, LxxEquivalentStepWord> stepWords,
        IReadOnlyList<LxxEquivalentVerseWord> words, IReadOnlyDictionary<int, IReadOnlyList<LxxConfirmedHebrewWord>> confirmed)
    {
        var wordsById = words.ToDictionary(w => w.LxxWordId);
        int comparable = 0, different = 0;
        var tsv = new StringBuilder("Hebrew ref\tSwete ref\tSwete word\tMACULA\tConfirmed\tLxxWordId\tTokenId\n");
        foreach (var token in tokens)
        {
            if (results[token.Id].LxxWordId is not int wordId || !confirmed.TryGetValue(wordId, out var own))
            {
                continue;
            }

            comparable++;
            var macula = stepWords[token.Id];
            if (!LxxEquivalentResolver.Differs(own.Select(w => w.StepWordId).ToList(), [macula.StepWordId]))
            {
                continue;
            }

            different++;
            var word = wordsById[wordId];
            tsv.Append(CultureInfo.InvariantCulture,
                $"{MaculaRefOf(token)}\t{word.SweteRef}\t{word.Greek}\t{macula.Hebrew}\t{string.Join(' ', own.Select(w => w.Hebrew))}\t{wordId}\t{token.Id}\n");
        }

        _logger.LogInformation("Confirmed links: {Comparable} LXX words with a word match, {Different} differ from MACULA", comparable, different);
        return tsv.ToString();
    }

    private static string Sample(List<MaculaToken> tokens, Dictionary<string, LxxEquivalentResult> results, IReadOnlyList<LxxEquivalentVerseWord> words)
    {
        var matches = tokens.Where(t => results[t.Id].Outcome == LxxEquivalentOutcome.Word).OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();
        new Random(SampleSeed).Shuffle(matches);
        var sample = matches.Take(SampleSize).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();

        // The same words the matcher saw.
        var verses = words.Where(w => w.TextForm is "" or "og").ToLookup(w => w.LxxRefId);
        var wordKeys = words.ToDictionary(w => w.LxxWordId, w => w.LxxRefId);
        var hebrewWords = tokens.ToLookup(t => (t.BibleBookId, t.Chapter, t.Verse, t.WordNo));

        var tsv = new StringBuilder("Ok (j/n)\tNote\tNo\tHebrew ref\tSwete ref\tHebrew word\tHebrew morpheme\tGloss\tMatched Swete word\tSwete verse (match in [[ ]])\tTokenId\n");
        var no = 0;
        foreach (var token in sample)
        {
            var result = results[token.Id];
            var verse = verses[wordKeys[result.LxxWordId!.Value]].ToList();
            var text = string.Join(' ', verse.Select(w => w.LxxWordId == result.LxxWordId ? $"[[{w.Greek}]]" : w.Greek));
            var sweteRef = verse.Single(w => w.LxxWordId == result.LxxWordId).SweteRef;
            var hebrew = string.Concat(hebrewWords[(token.BibleBookId, token.Chapter, token.Verse, token.WordNo)].Select(t => t.Text));
            tsv.Append(CultureInfo.InvariantCulture,
                $"\t\t{++no}\t{MaculaRefOf(token)}\t{sweteRef}\t{hebrew}\t{token.Text}\t{token.Gloss}\t{result.Form}\t{text}\t{token.Id}\n");
        }

        return tsv.ToString();
    }

    private async Task WriteSampleAsync(string directory, string content, CancellationToken token)
    {
        const string name = "lxx-equivalents-sample";
        var path = _fileService.Combine(directory, name + ".tsv");
        var filled = _fileService.FileExists(path)
                     && File.ReadLines(path).Skip(1).Any(l => !l.StartsWith("\t\t", StringComparison.Ordinal));
        await WriteAsync(directory, filled ? name + ".new.tsv" : name + ".tsv", content, token);
    }

    private async Task WriteAsync(string directory, string fileName, string content, CancellationToken token)
    {
        var path = _fileService.Combine(directory, fileName);
        await _fileService.WriteAllTextAsync(path, content, new UTF8Encoding(false), token);
        _logger.LogInformation("Report written to {Path}", path);
    }

    private static string MaculaRefOf(MaculaToken token)
        => string.Create(CultureInfo.InvariantCulture, $"{MaculaBookCodes.GetCode(token.BibleBookId)} {token.Chapter}:{token.Verse}!{token.WordNo}");

    private sealed class Counts
    {
        public int Morphemes, WithGreek, WithStrongs, Words, WordsWithGreek, ContentWords, ContentWord, ContentForm;
        public readonly int[] Outcomes = new int[Enum.GetValues<LxxEquivalentOutcome>().Length];
    }
}
