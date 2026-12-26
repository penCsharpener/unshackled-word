using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.Speakers;

/// <summary>
/// The files of the own speaker layer in <c>assets/seed/speakers</c> (roadmap 0041.9): export with the <c>speakerTags</c> manifest part and import
/// (SeedDb verb, setup step, maintainer job), with a dry run for the preview. The database logic lives in <see cref="SpeakerTagSeed"/>.
/// </summary>
public sealed class SpeakerTagSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly SeedManifestStore _manifestStore;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<SpeakerTagSeedService> _logger;

    public SpeakerTagSeedService(IDbConnectionFactory factory, IFileService fileService, SeedManifestStore manifestStore, IOptions<AppSettings> options,
        ILogger<SpeakerTagSeedService> logger)
    {
        _factory = factory;
        _fileService = fileService;
        _manifestStore = manifestStore;
        _settings = options.Value.DatabaseSeeding ?? new DatabaseSeedSettings();
        _logger = logger;
    }

    /// <summary>Why <c>assets</c> cannot be used (not configured or not reachable), or null.</summary>
    public string? CheckAvailable() =>
        string.IsNullOrWhiteSpace(_settings.SolutionAssetsPath) || !Directory.Exists(_settings.SolutionAssetsPath)
            ? "The assets folder is not reachable; mount the repo's assets folder writable and set AppSettings:DatabaseSeeding:SolutionAssetsPath."
            : null;

    public SeedLayout CreateRepoLayout() => new(_fileService, _settings);

    private SeedLayout RequireRepoLayout()
    {
        var problem = CheckAvailable();

        return problem is null ? CreateRepoLayout() : throw new InvalidOperationException(problem);
    }

    public async Task<SeedStepReport> ExportAsync(SeedLayout? layout, IProgress<string>? progress, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        using var connection = await _factory.CreateDbConnectionAsync(token);
        // one snapshot, so that the three files belong together
        using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);

        return await ExportAsync(connection, transaction, layout, progress, token);
    }

    public async Task<SeedStepReport> ExportAsync(IDbConnection connection, IDbTransaction? transaction, SeedLayout layout, IProgress<string>? progress,
        CancellationToken token)
    {
        progress?.Report("Exporting the own speaker tags, run items and app speakers");
        var data = await SpeakerTagSeed.ReadAsync(connection, transaction, await ListedKeysAsync(layout, token), token);

        List<SeedFileEntry> entries =
        [
            await WriteAsync(layout, SeedLayout.SpeakerTagsPath, data.Tags.Count, SpeakerTagSeedFiles.Serialize(data.Tags), token),
            await WriteAsync(layout, SeedLayout.SpeakerRunItemsPath, data.Items.Count, SpeakerTagSeedFiles.Serialize(data.Items), token),
            await WriteAsync(layout, SeedLayout.AppSpeakersPath, data.AppSpeakers.Count, SpeakerTagSeedFiles.Serialize(data.AppSpeakers), token),
        ];
        var manifest = await _manifestStore.ReadAsync(layout.ManifestPath, token) ?? new SeedManifest();
        manifest.SpeakerTags = new SeedKind { SeedVersion = SeedVersion.Compute(entries), Rows = entries.Sum(e => e.Rows), Files = entries };
        await _manifestStore.WriteKeepingExportTimeAsync(layout.ManifestPath, manifest, token);

        _logger.LogInformation("Speaker tag seed export: {Tags} tags, {Items} run items, {Speakers} app speakers", data.Tags.Count, data.Items.Count,
            data.AppSpeakers.Count);
        progress?.Report($"Wrote {data.Tags.Count} speaker tags, {data.Items.Count} run items and {data.AppSpeakers.Count} speakers to seed/{SeedLayout.SpeakersFolder}");

        return new SeedStepReport { Kind = SpeakerTagSeed.Kind, Action = "export", SeedVersion = manifest.SpeakerTags.SeedVersion }
            .WithCount(SpeakerTagSeed.TagsCount, data.Tags.Count)
            .WithCount(SpeakerTagSeed.ItemsCount, data.Items.Count)
            .WithCount(SpeakerTagSeed.SpeakersCount, data.AppSpeakers.Count);
    }

    /// <summary>The keys of <c>speakers.csv</c>, from the target folder or else the repo.</summary>
    private async Task<HashSet<string>> ListedKeysAsync(SeedLayout layout, CancellationToken token)
    {
        var path = layout.Resolve(SeedLayout.SpeakersPath);
        if (!_fileService.FileExists(path) && CheckAvailable() is null)
        {
            path = CreateRepoLayout().Resolve(SeedLayout.SpeakersPath);
        }

        return _fileService.FileExists(path)
            ? SpeakerSeed.ParseSpeakers(await File.ReadAllBytesAsync(path, token)).Select(s => s.Key).ToHashSet(StringComparer.Ordinal)
            : [];
    }

    private async Task<SeedFileEntry> WriteAsync(SeedLayout layout, string relativePath, int rows, (byte[] Bytes, string Sha256) file, CancellationToken token)
    {
        var path = layout.Resolve(relativePath);
        _fileService.CreateDirectoryIfNotExists(Path.GetDirectoryName(path)!);
        await _fileService.WriteAllBytesAsync(path, file.Bytes, token);

        return new SeedFileEntry { Path = relativePath, Rows = rows, Sha256 = file.Sha256 };
    }

    /// <summary>The files, or null when none exists (a missing single file counts as empty).</summary>
    public async Task<SpeakerTagSeedData?> ReadFilesAsync(SeedLayout layout, CancellationToken token)
    {
        async Task<byte[]?> Bytes(string relativePath)
        {
            var path = layout.Resolve(relativePath);
            return _fileService.FileExists(path) ? await File.ReadAllBytesAsync(path, token) : null;
        }

        var tags = await Bytes(SeedLayout.SpeakerTagsPath);
        var items = await Bytes(SeedLayout.SpeakerRunItemsPath);
        var speakers = await Bytes(SeedLayout.AppSpeakersPath);

        return tags is null && items is null && speakers is null
            ? null
            : new SpeakerTagSeedData(tags is null ? [] : SpeakerTagSeedFiles.ParseTags(tags), items is null ? [] : SpeakerTagSeedFiles.ParseItems(items),
                speakers is null ? [] : SpeakerTagSeedFiles.ParseAppSpeakers(speakers));
    }

    /// <summary>Imports the files; <paramref name="dryRun"/> runs the same import and rolls it back, so the report shows what would change.</summary>
    public async Task<SeedStepReport> ImportAsync(bool dryRun, SeedLayout? layout, IProgress<string>? progress, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        var data = await ReadFilesAsync(layout, token);
        if (data is null)
        {
            return SeedStepReport.Skip(SpeakerTagSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        progress?.Report($"Reading seed/{SeedLayout.SpeakersFolder}");
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var report = await SpeakerTagSeed.ImportAsync(connection, transaction, data, token);
        report.SeedVersion = (await _manifestStore.ReadAsync(layout.ManifestPath, token))?.SpeakerTags?.SeedVersion;

        if (dryRun)
        {
            transaction.Rollback();
            if (!report.Skipped)
            {
                report.Action = "preview";
            }
        }
        else
        {
            transaction.Commit();
            _logger.LogInformation("Speaker tag seed import: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        return report;
    }
}
