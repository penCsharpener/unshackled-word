using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Speakers;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Abstractions;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>
/// Setup step <c>speaker-source</c> (roadmap 0041.3): downloads the speaker files (cached), aligns their word list with the STEP words and reloads
/// <c>SpeakerSourceWords</c>. Also run after every STEP word import. An unchanged result writes nothing to the database. The report goes to
/// <c>temp/speakers/report.tsv</c>.
/// </summary>
public sealed class SpeakerSourceImporter : IRunner
{
    private readonly SpeakerDownloader _downloader;
    private readonly ISpeakerSourceRepository _repository;
    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<SpeakerSourceImporter> _logger;

    public SpeakerSourceImporter(SpeakerDownloader downloader, ISpeakerSourceRepository repository, IFileService fileService, IOptions<AppSettings> options,
        ILogger<SpeakerSourceImporter> logger)
    {
        _downloader = downloader;
        _repository = repository;
        _fileService = fileService;
        _settings = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public Task<bool> HasImportAsync(CancellationToken token = default) => _repository.HasImportAsync(token);

    public async Task Run(CancellationToken token = default)
    {
        var watch = Stopwatch.StartNew();
        var speakerIds = await _repository.GetSpeakerIdsBySourceNameAsync(token);
        if (speakerIds.Count == 0)
        {
            throw new InvalidOperationException("No speaker names in the database: run the step 'speakers' first.");
        }

        var files = await _downloader.DownloadAsync(token);
        var errors = new SortedSet<string>(StringComparer.Ordinal);

        List<SpeakerListWord> listWords;
        using (var reader = new StreamReader(files.WordsPath, Encoding.UTF8))
        {
            listWords = SpeakerSourceReader.ReadWords(reader);
        }

        List<SpeakerSpan> spans;
        using (var reader = new StreamReader(files.SpansPath, Encoding.UTF8))
        {
            spans = SpeakerSourceReader.ReadSpans(reader);
        }

        List<GlyssenLine> glyssen;
        using (var reader = new StreamReader(files.GlyssenPath, Encoding.UTF8))
        {
            glyssen = SpeakerSourceReader.ReadGlyssen(reader);
        }

        var singleSpeakers = SpeakerAssigner.SingleSpeakers(glyssen, speakerIds, errors);
        var dialogue = new SpeakerDialogueRule(glyssen, speakerIds);

        var (ranges, spanErrors) = SpeakerSpanResolver.Resolve(listWords, spans);
        errors.UnionWith(spanErrors);
        var books = SpeakerAssigner.BuildWords(listWords, ranges, speakerIds, errors);

        var rows = new List<SpeakerSourceRow>(350_000);
        var reports = new List<SpeakerBookReport>(66);
        for (var bookId = 1; bookId <= 66; bookId++)
        {
            token.ThrowIfCancellationRequested();
            var stepWords = await _repository.GetStepWordsAsync(bookId, token);
            var (bookRows, report) = SpeakerAssigner.AssignBook(bookId, books.GetValueOrDefault(bookId) ?? [], stepWords, singleSpeakers, dialogue);
            rows.AddRange(bookRows);
            reports.Add(report);
        }

        if (rows.Count == 0)
        {
            throw new InvalidOperationException("The speaker data matches no STEP word: run the step 'step-text' first. The cache was not changed.");
        }

        var changed = await _repository.ReplaceAsync(rows,
        [
            new SpeakerImportMarker(SpeakerDownloader.Quotations, files.QuotationsCommit),
            new SpeakerImportMarker(SpeakerDownloader.Glyssen, files.GlyssenCommit),
        ], token);
        await _repository.ReplaceReportAsync(reports.Select(r => new SpeakerImportBook(r.BibleBookId, r.SourceWords, r.Aligned, r.WithSpeaker, r.Filled, r.Open,
            r.SpansKept, r.SpansCorrected, r.SpansOpened)).ToList(), token);

        var directory = _fileService.Combine(_settings.SolutionTempPath, "speakers");
        _fileService.CreateDirectoryIfNotExists(directory);
        var path = _fileService.Combine(directory, "report.tsv");
        await _fileService.WriteAllTextAsync(path, SpeakerReport.Format(reports, errors), Encoding.UTF8, token);

        var ot = SpeakerReport.Total(reports.Where(r => r.BibleBookId < 40));
        var nt = SpeakerReport.Total(reports.Where(r => r.BibleBookId >= 40));
        _logger.LogInformation("Speaker source in {Seconds:0.0} s: {Rows} words ({Change}), aligned OT {Ot:0.00} %, NT {Nt:0.00} %, spans kept/corrected/opened OT {OtKept}/{OtCorrected}/{OtOpened}, NT {NtKept}/{NtCorrected}/{NtOpened}, {Errors} errors, report {Path}",
            watch.Elapsed.TotalSeconds, rows.Count, changed ? "written" : "unchanged", ot.Rate, nt.Rate,
            ot.SpansKept, ot.SpansCorrected, ot.SpansOpened, nt.SpansKept, nt.SpansCorrected, nt.SpansOpened, errors.Count, path);
        foreach (var error in errors.Take(20))
        {
            _logger.LogError("Speaker source: {Error}", error);
        }
    }
}
