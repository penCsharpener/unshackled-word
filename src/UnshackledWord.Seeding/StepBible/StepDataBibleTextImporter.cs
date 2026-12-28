using UnshackledWord.Application.Abstractions.Step;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Domain.Models.Dbo.Step;
using UnshackledWord.Domain.Models.Extensions;
using UnshackledWord.Seeding.Abstractions;
using UnshackledWord.Seeding.Macula;
using UnshackledWord.Seeding.Speakers;
using Microsoft.Extensions.Logging;
using UnshackledWord.Seeding.StepBible.Models;

namespace UnshackledWord.Seeding.StepBible;

public sealed class StepDataBibleTextImporter : IRunner
{
    private readonly StepGithubDownloader _githubDownloader;
    private readonly StepGreekFileStrategy _greekFileStrategy;
    private readonly StepHebrewFileStrategy _hebrewFileStrategy;
    private readonly IStepGreekWordsRepository _stepGreekWordsRepository;
    private readonly IStepHebrewWordsRepository _stepHebrewWordsRepository;
    private readonly StepImportResult _importResult;
    private readonly MaculaAlignmentService? _maculaAlignment;
    private readonly LxxEquivalentService? _lxxEquivalents;
    private readonly SpeakerSourceImporter? _speakerSource;
    private readonly ILogger<StepDataBibleTextImporter> _logger;

    public StepDataBibleTextImporter(StepGithubDownloader githubDownloader,
        StepGreekFileStrategy greekFileStrategy,
        StepHebrewFileStrategy hebrewFileStrategy,
        IStepGreekWordsRepository stepGreekWordsRepository,
        IStepHebrewWordsRepository stepHebrewWordsRepository,
        StepImportResult importResult,
        ILogger<StepDataBibleTextImporter> logger,
        MaculaAlignmentService? maculaAlignment = null,
        SpeakerSourceImporter? speakerSource = null,
        LxxEquivalentService? lxxEquivalents = null)
    {
        _maculaAlignment = maculaAlignment;
        _lxxEquivalents = lxxEquivalents;
        _speakerSource = speakerSource;
        _githubDownloader = githubDownloader;
        _greekFileStrategy = greekFileStrategy;
        _hebrewFileStrategy = hebrewFileStrategy;
        _stepGreekWordsRepository = stepGreekWordsRepository;
        _stepHebrewWordsRepository = stepHebrewWordsRepository;
        _importResult = importResult;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var files = await _githubDownloader.DownloadFileAsync(token);
        var totalGreekEntries = new List<StepAmalgamatedGreekEntry>();
        var totalHebrewEntries = new List<StepAmalgamatedHebrewEntry>();

        foreach (var file in files)
        {
            if (file.Contains("Amalgamated Greek"))
            {
                var entries = await _greekFileStrategy.SaveToDatabase(file, token);
                totalGreekEntries.AddRange(entries);
                continue;
            }

            if (file.Contains("Amalgamated Hebrew"))
            {
                var entries = await _hebrewFileStrategy.SaveToDatabase(file, token);
                totalHebrewEntries.AddRange(entries);
            }
        }

        var greekWords = totalGreekEntries.ToDbo().SortByBibleOrder().EnumerateWithIds().ToList();
        var insertedGreekWords = await _stepGreekWordsRepository.BulkInsertAsync(greekWords, token);
        _importResult.InsertedGreekWords = insertedGreekWords;
        await RefreshGreekEditionsIfNeededAsync(insertedGreekWords, token);

        var hebrewWords = totalHebrewEntries.ToDbo().SortByBibleOrder().EnumerateWithIds().ToList();
        // Read by VerseSimilarityRunner (roadmap 0027.2), which rebuilds after the Hebrew normalization only when words were inserted.
        _importResult.InsertedHebrewWords = await _stepHebrewWordsRepository.BulkInsertAsync(hebrewWords, token);

        await RealignMaculaIfNeededAsync(_importResult, _maculaAlignment, _lxxEquivalents, token);
        await RebuildSpeakersIfNeededAsync(_importResult, _speakerSource, token);
    }

    /// <summary>
    /// The speaker cache points at STEP words by position (roadmap 0041.3): new STEP rows mean a new alignment, from the cached files. Skipped when this run
    /// inserted no STEP word or the speaker source was never imported. Returns whether the rebuild ran.
    /// </summary>
    public static async Task<bool> RebuildSpeakersIfNeededAsync(StepImportResult importResult, SpeakerSourceImporter? speakerSource, CancellationToken token = default)
    {
        if (!importResult.WordsInserted || speakerSource is null || !await speakerSource.HasImportAsync(token))
        {
            return false;
        }

        await speakerSource.Run(token);
        return true;
    }

    /// <summary>
    /// The MACULA tokens point at STEP word ids (roadmap 0033.4): new STEP rows mean a new alignment, and after it
    /// the LXX equivalents are matched again (roadmap 0043.3). Skipped when this run inserted no STEP word;
    /// a no-op while no MACULA token is imported. Returns whether the alignment ran.
    /// </summary>
    public static async Task<bool> RealignMaculaIfNeededAsync(StepImportResult importResult, MaculaAlignmentService? maculaAlignment,
        LxxEquivalentService? lxxEquivalents, CancellationToken token = default)
    {
        if (!importResult.WordsInserted || maculaAlignment is null)
        {
            return false;
        }

        await maculaAlignment.AlignAllAsync(token);
        if (lxxEquivalents is not null)
        {
            await lxxEquivalents.MatchAllAsync(token);
        }

        return true;
    }

    /// <summary>
    /// Rebuilds the word editions (roadmap 0025) only when this run inserted Greek words, or when there are words but no edition rows (self-healing
    /// after an interrupted run). A skipped STEP import leaves the ~1.1M rows alone: SeedDb runs on every start, and the refresh truncates and
    /// rebuilds (~20 s, table locked) what the live API reads.
    /// </summary>
    public async Task RefreshGreekEditionsIfNeededAsync(int insertedGreekWords, CancellationToken token = default)
    {
        if (insertedGreekWords == 0 && !await _stepGreekWordsRepository.EditionsMissingAsync(token))
        {
            _logger.LogInformation("Greek editions up to date, no refresh");
            return;
        }

        var editionRows = await _stepGreekWordsRepository.RefreshEditionsAsync(token);
        _logger.LogInformation("Greek editions refreshed: {count} rows", editionRows);
    }
}
