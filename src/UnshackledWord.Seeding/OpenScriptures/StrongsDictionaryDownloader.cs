using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;

namespace UnshackledWord.Seeding.OpenScriptures;

/// <summary>Local copies of the two dictionary files after <see cref="StrongsDictionaryDownloader.DownloadAsync"/>.</summary>
public sealed record StrongsDictionaryFiles(string Commit, string GreekPath, string HebrewPath);

/// <summary>
/// Downloads the Strong's Greek and Hebrew dictionaries of Open Scriptures (about 3 MB, CC-BY-SA, never redistributed) from the pinned commit into
/// <c>&lt;SolutionTempPath&gt;/SeedData/OpenScriptures/&lt;commit&gt;/</c> (roadmap 0034.5), modelled on <see cref="Macula.MaculaDownloader"/>. The marker file
/// <c>commit.txt</c> in that folder is written after both files are complete, so a half-finished download is fetched again.
/// </summary>
public sealed class StrongsDictionaryDownloader
{
    private const string MarkerFileName = "commit.txt";

    private readonly IFileService _fileService;
    private readonly HttpClient _httpClient;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<StrongsDictionaryDownloader> _logger;

    public StrongsDictionaryDownloader(HttpClient httpClient, IFileService fileService, IOptions<AppSettings> options, ILogger<StrongsDictionaryDownloader> logger)
    {
        _httpClient = httpClient;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public string Commit => _options.StrongsDictionary.Commit;

    public string DirectoryPath => _fileService.Combine(_options.SolutionTempPath, "SeedData", "OpenScriptures");

    /// <summary>Downloads (or reuses) both files of the pinned commit; throws when the commit is not set or a download fails.</summary>
    public async Task<StrongsDictionaryFiles> DownloadAsync(CancellationToken token = default)
    {
        var settings = _options.StrongsDictionary;
        if (string.IsNullOrWhiteSpace(settings.Commit))
        {
            throw new InvalidOperationException("AppSettings:DatabaseSeeding:StrongsDictionary:Commit is not set.");
        }

        _fileService.CreateDirectoryIfNotExists(_fileService.Combine(_options.SolutionTempPath, "SeedData"));
        _fileService.CreateDirectoryIfNotExists(DirectoryPath);

        var directory = _fileService.Combine(DirectoryPath, settings.Commit);
        var marker = _fileService.Combine(directory, MarkerFileName);
        var greek = _fileService.Combine(directory, _fileService.GetFileName(settings.GreekPath));
        var hebrew = _fileService.Combine(directory, _fileService.GetFileName(settings.HebrewPath));

        if (File.Exists(marker) && (await File.ReadAllTextAsync(marker, token)).Trim() == settings.Commit && File.Exists(greek) && File.Exists(hebrew))
        {
            _logger.LogInformation("Strong's dictionaries of {Commit} are cached in {Directory}", settings.Commit, directory);

            return new StrongsDictionaryFiles(settings.Commit, greek, hebrew);
        }

        if (_fileService.DirectoryExists(directory))
        {
            _fileService.DeleteFolderRecursively(directory);
        }

        _fileService.CreateDirectoryIfNotExists(directory);
        foreach (var (path, local) in new[] { (settings.GreekPath, greek), (settings.HebrewPath, hebrew) })
        {
            var url = $"{settings.RawBaseUrl.TrimEnd('/')}/{settings.Repo}/{settings.Commit}/{path}";
            _logger.LogInformation("Downloading {Url}", url);
            using var response = await _httpClient.GetAsync(url, token);
            response.EnsureSuccessStatusCode();
            await using var target = File.Create(local);
            await response.Content.CopyToAsync(target, token);
        }

        await File.WriteAllTextAsync(marker, settings.Commit + "\n", token);

        return new StrongsDictionaryFiles(settings.Commit, greek, hebrew);
    }
}
