using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.ColorLayers;

/// <summary>
/// The files of the colour layers in <c>assets/seed/color-layers</c> (roadmap 0044.11): export with the <c>colorLayers</c> manifest part and import
/// (SeedDb verb, setup step, maintainer job), with a dry run for the preview. The database logic lives in <see cref="ColorLayerSeed"/>.
/// </summary>
public sealed class ColorLayerSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly SeedManifestStore _manifestStore;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<ColorLayerSeedService> _logger;

    public ColorLayerSeedService(IDbConnectionFactory factory, IFileService fileService, SeedManifestStore manifestStore, IOptions<AppSettings> options,
        ILogger<ColorLayerSeedService> logger)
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
        // one snapshot, so that the files belong together
        using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);

        return await ExportAsync(connection, transaction, layout, progress, token);
    }

    public async Task<SeedStepReport> ExportAsync(IDbConnection connection, IDbTransaction? transaction, SeedLayout layout, IProgress<string>? progress,
        CancellationToken token)
    {
        progress?.Report("Exporting the colour layers picked for the seed");
        var data = await ColorLayerSeed.ReadAsync(connection, transaction, token);
        // what the import would refuse is not written
        ColorLayerSeedFiles.Validate(data);

        List<SeedFileEntry> entries =
        [
            await WriteAsync(layout, SeedLayout.ColorLayersPath, data.Layers.Count, ColorLayerSeedFiles.Serialize(data.Layers), token),
            await WriteAsync(layout, SeedLayout.ColorStylesPath, data.Styles.Count, ColorLayerSeedFiles.Serialize(data.Styles), token),
            await WriteAsync(layout, SeedLayout.ColorSpansPath, data.Spans.Count, ColorLayerSeedFiles.Serialize(data.Spans), token),
            await WriteAsync(layout, SeedLayout.ColorBulkTagsPath, data.BulkTags.Count, ColorLayerSeedFiles.Serialize(data.BulkTags), token),
            await WriteAsync(layout, SeedLayout.ColorGroupsPath, data.Groups.Count, ColorLayerSeedFiles.Serialize(data.Groups), token),
        ];
        var manifest = await _manifestStore.ReadAsync(layout.ManifestPath, token) ?? new SeedManifest();
        manifest.ColorLayers = new SeedKind { SeedVersion = SeedVersion.Compute(entries), Rows = entries.Sum(e => e.Rows), Files = entries };
        await _manifestStore.WriteKeepingExportTimeAsync(layout.ManifestPath, manifest, token);

        _logger.LogInformation("Colour layer seed export: {Layers} layers, {Styles} styles, {Spans} reader tags, {Rules} rules", data.Layers.Count,
            data.Styles.Count, data.Spans.Count, data.BulkTags.Count);
        progress?.Report($"Wrote {data.Layers.Count} colour layers to seed/{SeedLayout.ColorLayersFolder}");

        var report = new SeedStepReport { Kind = ColorLayerSeed.Kind, Action = "export", SeedVersion = manifest.ColorLayers.SeedVersion }
            .WithCount(ColorLayerSeed.LayersCount, data.Layers.Count)
            .WithCount(ColorLayerSeed.StylesCount, data.Styles.Count)
            .WithCount(ColorLayerSeed.SpansCount, data.Spans.Count)
            .WithCount(ColorLayerSeed.BulkTagsCount, data.BulkTags.Count);

        return data.Groups.Count > 0 ? report.WithCount(ColorLayerSeed.GroupsCount, data.Groups.Count) : report;
    }

    private async Task<SeedFileEntry> WriteAsync(SeedLayout layout, string relativePath, int rows, (byte[] Bytes, string Sha256) file, CancellationToken token)
    {
        var path = layout.Resolve(relativePath);
        _fileService.CreateDirectoryIfNotExists(Path.GetDirectoryName(path)!);
        await _fileService.WriteAllBytesAsync(path, file.Bytes, token);

        return new SeedFileEntry { Path = relativePath, Rows = rows, Sha256 = file.Sha256 };
    }

    /// <summary>The files, or null when none exists. A single missing file is an error: read as empty it would empty the layers.</summary>
    public async Task<ColorLayerSeedData?> ReadFilesAsync(SeedLayout layout, CancellationToken token)
    {
        string[] files = [SeedLayout.ColorLayersPath, SeedLayout.ColorStylesPath, SeedLayout.ColorSpansPath, SeedLayout.ColorBulkTagsPath];
        var missing = files.Where(f => !_fileService.FileExists(layout.Resolve(f))).ToList();
        if (missing.Count == files.Length)
        {
            return null;
        }

        if (missing.Count > 0)
        {
            throw new InvalidDataException($"The colour layer seed is incomplete, missing: {string.Join(", ", missing)}");
        }

        var bytes = new List<byte[]>();
        foreach (var file in files)
        {
            bytes.Add(await File.ReadAllBytesAsync(layout.Resolve(file), token));
        }

        // seeds written before the word groups have no file of them
        var groups = layout.Resolve(SeedLayout.ColorGroupsPath);

        return ColorLayerSeedFiles.Parse(bytes[0], bytes[1], bytes[2], bytes[3],
            _fileService.FileExists(groups) ? await File.ReadAllBytesAsync(groups, token) : null);
    }

    /// <summary>Imports the files; <paramref name="dryRun"/> runs the same import and rolls it back, so the report shows what would change.</summary>
    public async Task<SeedStepReport> ImportAsync(bool dryRun, SeedLayout? layout, IProgress<string>? progress, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        var data = await ReadFilesAsync(layout, token);
        if (data is null)
        {
            return SeedStepReport.Skip(ColorLayerSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        progress?.Report($"Reading seed/{SeedLayout.ColorLayersFolder}");
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var report = await ColorLayerSeed.ImportAsync(connection, transaction, data, token);
        report.SeedVersion = (await _manifestStore.ReadAsync(layout.ManifestPath, token))?.ColorLayers?.SeedVersion;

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
            _logger.LogInformation("Colour layer seed import: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        return report;
    }
}
