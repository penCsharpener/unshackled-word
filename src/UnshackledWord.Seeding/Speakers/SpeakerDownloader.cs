using System.Text;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;

namespace UnshackledWord.Seeding.Speakers;

/// <summary>Local files after <see cref="SpeakerDownloader.DownloadAsync"/>.</summary>
public sealed record SpeakerSourceFiles(string QuotationsCommit, string GlyssenCommit, string SpansPath, string WordsPath, string GlyssenPath);

/// <summary>
/// Downloads the three speaker files of roadmap 0041.3 from their pinned commits into <c>&lt;SolutionTempPath&gt;/SeedData/Speakers/</c>, like
/// <see cref="Macula.MaculaDownloader"/>: <c>commit.txt</c> (one line <c>source=commit</c> per source) records where the files came from, so a changed commit
/// downloads that source again, and cached files are reused.
/// </summary>
public sealed class SpeakerDownloader
{
    public const string Quotations = "speaker-quotations";
    public const string Glyssen = "glyssen";

    private const string MarkerFileName = "commit.txt";

    private readonly IFileService _fileService;
    private readonly HttpClient _httpClient;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<SpeakerDownloader> _logger;

    public SpeakerDownloader(HttpClient httpClient, IFileService fileService, IOptions<AppSettings> options, ILogger<SpeakerDownloader> logger)
    {
        _httpClient = httpClient;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public string DirectoryPath => _fileService.Combine(_options.SolutionTempPath, "SeedData", "Speakers");

    public async Task<SpeakerSourceFiles> DownloadAsync(CancellationToken token = default)
    {
        var settings = _options.Speakers;
        if (string.IsNullOrWhiteSpace(settings.QuotationsCommit) || string.IsNullOrWhiteSpace(settings.GlyssenCommit))
        {
            throw new InvalidOperationException("AppSettings:DatabaseSeeding:Speakers:QuotationsCommit and GlyssenCommit must be set.");
        }

        _fileService.CreateDirectoryIfNotExists(_fileService.Combine(_options.SolutionTempPath, "SeedData"));
        _fileService.CreateDirectoryIfNotExists(DirectoryPath);

        var markers = await ReadMarkersAsync(token);
        // a source whose commit changed loses its marker first: an interrupted download must not leave a mix that counts as current
        foreach (var (source, commit) in new[] { (Quotations, settings.QuotationsCommit), (Glyssen, settings.GlyssenCommit) })
        {
            if (markers.TryGetValue(source, out var cached) && cached != commit)
            {
                DeleteFiles(source == Quotations ? [settings.SpansPath, settings.WordsPath] : [settings.GlyssenPath]);
                markers.Remove(source);
            }
        }

        await WriteMarkersAsync(markers, token);
        var spans = await GetAsync(markers, Quotations, settings.QuotationsRepo, settings.QuotationsCommit, settings.SpansPath, token);
        var words = await GetAsync(markers, Quotations, settings.QuotationsRepo, settings.QuotationsCommit, settings.WordsPath, token);
        markers[Quotations] = settings.QuotationsCommit;
        await WriteMarkersAsync(markers, token);
        var glyssen = await GetAsync(markers, Glyssen, settings.GlyssenRepo, settings.GlyssenCommit, settings.GlyssenPath, token);
        markers[Glyssen] = settings.GlyssenCommit;
        await WriteMarkersAsync(markers, token);

        return new SpeakerSourceFiles(settings.QuotationsCommit, settings.GlyssenCommit, spans, words, glyssen);
    }

    private void DeleteFiles(string[] paths)
    {
        foreach (var path in paths.Select(p => _fileService.Combine(DirectoryPath, _fileService.GetFileName(p))))
        {
            File.Delete(path);
        }
    }

    /// <summary>Reuses a cached file; a stale one was deleted before.</summary>
    private async Task<string> GetAsync(Dictionary<string, string> markers, string source, string repo, string commit, string path, CancellationToken token)
    {
        var savePath = _fileService.Combine(DirectoryPath, _fileService.GetFileName(path));
        if (markers.ContainsKey(source) && _fileService.FileExists(savePath))
        {
            return savePath;
        }

        var url = $"{_options.Speakers.RawBaseUrl.TrimEnd('/')}/{repo}/{commit}/{path}";
        _logger.LogInformation("Downloading {Url}", url);
        using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        var tempPath = savePath + ".part";
        await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        await using (var httpStream = await response.Content.ReadAsStreamAsync(token))
        {
            await httpStream.CopyToAsync(fileStream, token);
        }

        File.Move(tempPath, savePath, overwrite: true);
        return savePath;
    }

    private async Task<Dictionary<string, string>> ReadMarkersAsync(CancellationToken token)
    {
        var markers = new Dictionary<string, string>();
        var path = _fileService.Combine(DirectoryPath, MarkerFileName);
        if (!_fileService.FileExists(path))
        {
            return markers;
        }

        foreach (var line in await _fileService.ReadAllLinesAsync(path, Encoding.UTF8, token))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
            {
                markers[parts[0]] = parts[1];
            }
        }

        return markers;
    }

    private Task WriteMarkersAsync(Dictionary<string, string> markers, CancellationToken token)
        => _fileService.WriteAllTextAsync(_fileService.Combine(DirectoryPath, MarkerFileName),
            string.Join('\n', markers.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => $"{m.Key}={m.Value}")) + "\n", Encoding.UTF8, token);
}
