using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Abstractions;
using UnshackledWord.Seeding.StepBible;
using UnshackledWord.Seeding.StepBible.LexiconParser;

namespace UnshackledWord.Seeding.PlaceLocations;

/// <summary>
/// Setup step <c>place-locations</c> (roadmap 0048.1): downloads the places of OpenBible.info (cached), joins them to the places of the cached STEP names
/// file and replaces <c>GeoPlaces</c>, <c>GeoPlaceCandidates</c> and <c>GeoPlaceVerses</c>. Does nothing when commit, STEP file and matching rule are those
/// of the last import. The report with every skipped pair goes to <c>temp/place-locations/report.tsv</c>.
/// </summary>
public sealed class PlaceLocationImporter : IRunner
{
    /// <summary>Fewer matches mean that a source has changed its format: such an import is rejected and the stored rows stay.</summary>
    public const int MinimumMatches = 5_500;

    private readonly PlaceLocationDownloader _downloader;
    private readonly StepGithubDownloader _stepDownloader;
    private readonly IGeoPlaceRepository _repository;
    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<PlaceLocationImporter> _logger;

    public PlaceLocationImporter(PlaceLocationDownloader downloader, StepGithubDownloader stepDownloader, IGeoPlaceRepository repository,
        IFileService fileService, IOptions<AppSettings> options, ILogger<PlaceLocationImporter> logger)
    {
        _downloader = downloader;
        _stepDownloader = stepDownloader;
        _repository = repository;
        _fileService = fileService;
        _settings = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public async Task Run(CancellationToken token = default)
    {
        var watch = Stopwatch.StartNew();
        var stepPath = _stepDownloader.PersonPlaceFilePath;
        if (!_fileService.FileExists(stepPath))
        {
            throw new InvalidOperationException($"The STEP names file is missing ('{stepPath}'): run the step 'step-lexicon' first.");
        }

        var key = new GeoImportKey(_downloader.Commit, await HashAsync(stepPath, token), PlaceMatcher.RuleVersion);
        if (await _repository.GetLastImportAsync(token) == key)
        {
            _logger.LogInformation("Place locations of {Commit} are already imported", key.Commit);

            return;
        }

        var readerVerses = await _repository.GetReaderVersesAsync(token);
        if (readerVerses.Count == 0)
        {
            throw new InvalidOperationException("The verse counting is missing: run the step 'elb1871-text' first.");
        }

        var files = await _downloader.DownloadAsync(token);
        var errors = new List<string>();
        var modern = GeoDatasetReader.ReadModern(File.ReadLines(files.ModernPath, Encoding.UTF8), errors);
        var places = GeoDatasetReader.ReadAncient(File.ReadLines(files.AncientPath, Encoding.UTF8), modern, errors);
        var stepPlaces = ReadStepPlaces(File.ReadLines(stepPath, Encoding.UTF8), errors);

        var (matches, skips) = PlaceMatcher.Match(stepPlaces, places);
        foreach (var error in errors.Take(20))
        {
            _logger.LogWarning("Place locations: {Error}", error);
        }

        if (matches.Count < MinimumMatches)
        {
            throw new InvalidOperationException(
                $"Only {matches.Count} places in verses match, at least {MinimumMatches} are expected: has the format of a source changed? The stored locations were kept.");
        }

        var import = PlaceLocationRows.Build(matches, skips, readerVerses);
        await _repository.ReplaceAsync(key, import.Counts, import.Places, import.Candidates, import.Verses, token);
        var reportPath = await WriteReportAsync(import, skips, errors, token);

        _logger.LogInformation(
            "Place locations of {Commit} in {Seconds:0.0} s: {Matches} of {Pairs} places in verses, {Places} places ({Secure} secure, {Disputed} disputed, {Unknown} unknown of which {Dropped} lost an OpenStreetMap point), {Errors} errors, report {Path}",
            key.Commit, watch.Elapsed.TotalSeconds, import.Counts.Matches, import.Counts.Pairs, import.Places.Count, import.CountOf(GeoCertainties.Secure),
            import.CountOf(GeoCertainties.Disputed), import.CountOf(GeoCertainties.Unknown), import.Counts.PointsDropped, errors.Count, reportPath);
        foreach (var reason in skips.GroupBy(s => s.Reason).OrderBy(g => g.Key))
        {
            _logger.LogInformation("Place locations skipped, {Reason}: {Count}", reason.Key, reason.Count());
        }
    }

    public static List<StepPlace> ReadStepPlaces(IEnumerable<string> lines, ICollection<string> errors)
    {
        var places = new List<StepPlace>();
        foreach (var record in StepNameRecordReader.Read(lines).OfType<PlaceRecord>())
        {
            if (string.IsNullOrWhiteSpace(record.Entity.Strongs))
            {
                errors.Add($"STEP place {record.UniqueName} has no Strong's number");
                continue;
            }

            places.Add(new StepPlace(record.UniqueName, record.Entity.Name, record.OpenBibleName, record.Entity.Strongs,
                record.AllReferences.Select(r => r.RefId).ToHashSet()));
        }

        return places;
    }

    private static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);

        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token));
    }

    private async Task<string> WriteReportAsync(PlaceLocationRows import, List<PlaceSkip> skips, List<string> errors, CancellationToken token)
    {
        var directory = _fileService.Combine(_settings.SolutionTempPath, "place-locations");
        _fileService.CreateDirectoryIfNotExists(directory);
        var path = _fileService.Combine(directory, "report.tsv");

        var report = new StringBuilder("Reason\tStepPlace\tOpenBibleName\tPairs\tVerses\n");
        foreach (var group in skips.GroupBy(s => (s.Reason, s.Step)).OrderBy(g => g.Key.Reason).ThenByDescending(g => g.Count()).ThenBy(g => g.Key.Step.Key, StringComparer.Ordinal))
        {
            report.Append($"{group.Key.Reason}\t{group.Key.Step.Key}\t{group.Key.Step.OpenBibleName}\t{group.Count()}\t{string.Join(' ', group.Select(s => s.Verse).Order())}\n");
        }

        foreach (var place in import.DroppedPoints)
        {
            report.Append($"OpenStreetMapPoint\t\t{place.Name}\t\t\n");
        }

        foreach (var error in errors)
        {
            report.Append($"Error\t{error}\t\t\t\n");
        }

        await _fileService.WriteAllTextAsync(path, report.ToString(), Encoding.UTF8, token);

        return path;
    }
}
