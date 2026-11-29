using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Domain.Models.Settings;

namespace UnshackledWord.Seeding.Macula;

/// <summary>Local files of one MACULA language after <see cref="MaculaDownloader.DownloadAsync"/>.</summary>
public sealed record MaculaLanguageFiles(string Language, string Commit, string TsvPath, string NodesDirectory, bool NodesDownloaded);

/// <summary>
/// Downloads MACULA Greek and MACULA Hebrew from their pinned commits into <c>&lt;SolutionTempPath&gt;/SeedData/Macula/{greek,hebrew}/</c> (roadmap 0033.3),
/// modelled on <see cref="Swete.SweteDownloader"/>. The marker file <c>commit.txt</c> (one line <c>language=commit</c> per language) records which
/// commit the files came from, so changing <c>AppSettings:DatabaseSeeding:Macula:GreekCommit</c>/<c>HebrewCommit</c> downloads that language again.
/// The token TSVs are needed for the import; the 28 + 930 syntax tree files (about 800 MB, only used from 0033.4) are fetched when
/// <c>includeNodes</c> is set. The Hebrew TSV lies in Git LFS and comes from <c>media.githubusercontent.com</c>; the node files are listed with the
/// GitHub API (<c>git/trees</c>) of the commit.
/// </summary>
public sealed class MaculaDownloader
{
    private const string MarkerFileName = "commit.txt";
    private const int NodeDownloadParallelism = 4;

    private readonly IFileService _fileService;
    private readonly HttpClient _httpClient;
    private readonly DatabaseSeedSettings _options;
    private readonly ILogger<MaculaDownloader> _logger;

    public MaculaDownloader(HttpClient httpClient, IFileService fileService, IOptions<AppSettings> options, ILogger<MaculaDownloader> logger)
    {
        _httpClient = httpClient;
        _fileService = fileService;
        _options = options.Value.DatabaseSeeding;
        _logger = logger;
    }

    public string DirectoryPath => _fileService.Combine(_options.SolutionTempPath, "SeedData", "Macula");

    /// <summary>Downloads (or reuses) both languages; throws when a download fails. Greek first.</summary>
    public async Task<IReadOnlyList<MaculaLanguageFiles>> DownloadAsync(bool includeNodes, CancellationToken token = default)
    {
        var settings = _options.Macula;
        _fileService.CreateDirectoryIfNotExists(_fileService.Combine(_options.SolutionTempPath, "SeedData"));
        _fileService.CreateDirectoryIfNotExists(DirectoryPath);

        var markers = await ReadMarkersAsync(token);
        var result = new List<MaculaLanguageFiles>();
        foreach (var (language, repo, commit, tsvPath, nodesPath, viaLfs) in new[]
                 {
                     (MaculaLanguages.Greek, settings.GreekRepo, settings.GreekCommit, settings.GreekTsvPath, settings.GreekNodesPath, false),
                     (MaculaLanguages.Hebrew, settings.HebrewRepo, settings.HebrewCommit, settings.HebrewTsvPath, settings.HebrewNodesPath, true),
                 })
        {
            if (string.IsNullOrWhiteSpace(commit))
            {
                throw new InvalidOperationException($"AppSettings:DatabaseSeeding:Macula:{(language == MaculaLanguages.Greek ? "GreekCommit" : "HebrewCommit")} is not set.");
            }

            var directory = _fileService.Combine(DirectoryPath, language);
            var nodesDirectory = _fileService.Combine(directory, "nodes");
            var stale = !markers.TryGetValue(language, out var cached) || cached != commit;
            if (stale && _fileService.DirectoryExists(directory))
            {
                _fileService.DeleteFolderRecursively(directory);
            }

            _fileService.CreateDirectoryIfNotExists(directory);

            var tsvLocal = _fileService.Combine(directory, _fileService.GetFileName(tsvPath));
            if (!_fileService.FileExists(tsvLocal))
            {
                var baseUrl = viaLfs ? settings.MediaBaseUrl : settings.RawBaseUrl;
                await DownloadFileAsync($"{baseUrl.TrimEnd('/')}/{repo}/{commit}/{tsvPath}", tsvLocal, token);
            }

            var nodesDownloaded = false;
            if (includeNodes)
            {
                await DownloadNodesAsync(repo, commit, nodesPath, nodesDirectory, token);
                nodesDownloaded = true;
            }

            markers[language] = commit;
            await WriteMarkersAsync(markers, token);
            result.Add(new MaculaLanguageFiles(language, commit, tsvLocal, nodesDirectory, nodesDownloaded));
        }

        return result;
    }

    private async Task DownloadNodesAsync(string repo, string commit, string nodesPath, string nodesDirectory, CancellationToken token)
    {
        _fileService.CreateDirectoryIfNotExists(nodesDirectory);

        var treeUrl = $"{_options.Macula.ApiBaseUrl.TrimEnd('/')}/repos/{repo}/git/trees/{commit}?recursive=1";
        using var response = await _httpClient.GetAsync(treeUrl, token);
        response.EnsureSuccessStatusCode();
        using var tree = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
        if (tree.RootElement.TryGetProperty("truncated", out var truncated) && truncated.GetBoolean())
        {
            throw new InvalidOperationException($"The GitHub file list of {repo}@{commit} is truncated.");
        }

        var prefix = nodesPath.TrimEnd('/') + "/";
        var files = tree.RootElement.GetProperty("tree").EnumerateArray()
            .Select(e => e.GetProperty("path").GetString()!)
            .Where(p => p.StartsWith(prefix, StringComparison.Ordinal) && p.EndsWith(".xml", StringComparison.Ordinal))
            .ToList();
        if (files.Count == 0)
        {
            throw new InvalidOperationException($"{repo}@{commit} has no node files under {nodesPath}.");
        }

        var missing = files.Where(p => !_fileService.FileExists(_fileService.Combine(nodesDirectory, _fileService.GetFileName(p)))).ToList();
        _logger.LogInformation("MACULA {Repo}: {Missing} of {Total} node files to download", repo, missing.Count, files.Count);
        await Parallel.ForEachAsync(missing, new ParallelOptions { MaxDegreeOfParallelism = NodeDownloadParallelism, CancellationToken = token },
            async (path, ct) => await DownloadFileAsync($"{_options.Macula.RawBaseUrl.TrimEnd('/')}/{repo}/{commit}/{path}",
                _fileService.Combine(nodesDirectory, _fileService.GetFileName(path)), ct));
    }

    private async Task DownloadFileAsync(string url, string savePath, CancellationToken token)
    {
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
            string.Join('\n', markers.OrderBy(m => m.Key).Select(m => $"{m.Key}={m.Value}")) + "\n", Encoding.UTF8, token);
}
