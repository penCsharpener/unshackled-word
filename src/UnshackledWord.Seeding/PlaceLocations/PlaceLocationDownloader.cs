using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;

namespace UnshackledWord.Seeding.PlaceLocations;

/// <summary>Local files after <see cref="PlaceLocationDownloader.DownloadAsync"/>.</summary>
public sealed record PlaceLocationFiles(string AncientPath, string ModernPath);

/// <summary>
/// Downloads the two place files of OpenBible.info (about 15 MB, CC BY 4.0, never redistributed) from the pinned commit into
/// <c>&lt;SolutionTempPath&gt;/SeedData/Geocoding/&lt;commit&gt;/</c> (roadmap 0048.1). A file gets its name only after it is complete, so an interrupted
/// download is fetched again and the folder name tells where the files came from.
/// </summary>
public sealed class PlaceLocationDownloader
{
    private readonly IFileService _fileService;
    private readonly HttpClient _httpClient;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<PlaceLocationDownloader> _logger;

    public PlaceLocationDownloader(HttpClient httpClient, IFileService fileService, IOptions<AppSettings> options, ILogger<PlaceLocationDownloader> logger)
    {
        _httpClient = httpClient;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    /// <summary>The pinned commit; throws when the settings name none.</summary>
    public string Commit => string.IsNullOrWhiteSpace(_options.PlaceLocations.Commit)
        ? throw new InvalidOperationException("AppSettings:DatabaseSeeding:PlaceLocations:Commit is not set.")
        : _options.PlaceLocations.Commit;

    public async Task<PlaceLocationFiles> DownloadAsync(CancellationToken token = default)
    {
        var directory = _options.SolutionTempPath;
        foreach (var part in new[] { "SeedData", "Geocoding", Commit })
        {
            directory = _fileService.Combine(directory, part);
            _fileService.CreateDirectoryIfNotExists(directory);
        }

        return new PlaceLocationFiles(
            await GetAsync(directory, _options.PlaceLocations.AncientPath, token),
            await GetAsync(directory, _options.PlaceLocations.ModernPath, token));
    }

    private async Task<string> GetAsync(string directory, string path, CancellationToken token)
    {
        var savePath = _fileService.Combine(directory, _fileService.GetFileName(path));
        if (_fileService.FileExists(savePath))
        {
            return savePath;
        }

        var settings = _options.PlaceLocations;
        var url = $"{settings.RawBaseUrl.TrimEnd('/')}/{settings.Repo}/{Commit}/{path}";
        _logger.LogInformation("Downloading {Url}", url);
        using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        var tempPath = savePath + ".part";
        await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await response.Content.CopyToAsync(fileStream, token);
        }

        File.Move(tempPath, savePath, overwrite: true);
        return savePath;
    }
}
