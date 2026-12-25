using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.PrintLayouts;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.PrintLayouts;

/// <summary>
/// The seed files of the printed editions <c>assets/seed/print-layouts</c> (roadmap 0040.14): export with the <c>printLayouts</c> manifest part,
/// import (maintainer job and the one-time apply on a fresh database) and the mirror preview. The database logic lives in
/// <see cref="PrintLayoutSeed"/>. <see cref="PrintLayoutColumnsCache"/> exists only in the Web API.
/// </summary>
public sealed class PrintLayoutSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly SeedManifestStore _manifestStore;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<PrintLayoutSeedService> _logger;
    private readonly PrintLayoutColumnsCache? _cache;

    public PrintLayoutSeedService(IDbConnectionFactory factory, IFileService fileService, SeedManifestStore manifestStore, IOptions<AppSettings> options,
        ILogger<PrintLayoutSeedService> logger, PrintLayoutColumnsCache? cache = null)
    {
        _factory = factory;
        _fileService = fileService;
        _manifestStore = manifestStore;
        _settings = options.Value.DatabaseSeeding ?? new DatabaseSeedSettings();
        _logger = logger;
        _cache = cache;
    }

    /// <summary>Why <c>assets</c> cannot be used (not configured or not reachable), or null.</summary>
    public string? CheckAvailable() =>
        string.IsNullOrWhiteSpace(_settings.SolutionAssetsPath) || !Directory.Exists(_settings.SolutionAssetsPath)
            ? "The assets folder is not reachable; mount the repo's assets folder writable and set AppSettings:DatabaseSeeding:SolutionAssetsPath."
            : null;

    public SeedLayout CreateRepoLayout() => new(_fileService, _settings);

    public async Task<SeedStepReport> ExportAsync(SeedLayout? layout, IProgress<string>? progress, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        using var connection = await _factory.CreateDbConnectionAsync(token);
        // one snapshot for the three files
        using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);

        return await ExportAsync(connection, transaction, layout, progress, token);
    }

    public async Task<SeedStepReport> ExportAsync(IDbConnection connection, IDbTransaction? transaction, SeedLayout layout, IProgress<string>? progress,
        CancellationToken token)
    {
        progress?.Report("Exporting the printed editions");
        var files = await PrintLayoutSeed.ReadAsync(connection, transaction, token);
        var entries = new List<SeedFileEntry>();

        foreach (var (relative, bytes, sha256, rows) in PrintLayoutSeed.Serialize(files))
        {
            var path = layout.Resolve(relative);
            _fileService.CreateDirectoryIfNotExists(Path.GetDirectoryName(path)!);
            await _fileService.WriteAllBytesAsync(path, bytes, token);
            entries.Add(new SeedFileEntry { Path = relative, Rows = rows, Sha256 = sha256 });
        }

        var manifest = await _manifestStore.ReadAsync(layout.ManifestPath, token) ?? new SeedManifest();
        manifest.PrintLayouts = new SeedKind { SeedVersion = SeedVersion.Compute(entries), Rows = entries.Sum(e => e.Rows), Files = entries };
        await _manifestStore.WriteKeepingExportTimeAsync(layout.ManifestPath, manifest, token);

        _logger.LogInformation("Printed edition export: {Editions} editions, {Pages} pages, {Breaks} paragraphs", files.Editions.Count, files.Pages.Count,
            files.Breaks.Count);
        progress?.Report($"Wrote {files.Editions.Count} editions with {files.Pages.Count} pages to seed/{SeedLayout.PrintLayoutsFolder}");

        return new SeedStepReport { Kind = PrintLayoutSeed.Kind, Action = "export", SeedVersion = manifest.PrintLayouts.SeedVersion }
            .WithCount("editions", files.Editions.Count)
            .WithCount("pages", files.Pages.Count)
            .WithCount("breaks", files.Breaks.Count);
    }

    /// <summary>The lines of the seed files, or null when one of them does not exist.</summary>
    public async Task<PrintLayoutSeedFiles?> ReadFilesAsync(SeedLayout layout, CancellationToken token)
    {
        async Task<byte[]?> Read(string relative)
        {
            var path = layout.Resolve(relative);

            return _fileService.FileExists(path) ? await File.ReadAllBytesAsync(path, token) : null;
        }

        var editions = await Read(SeedLayout.PrintLayoutEditionsPath);
        var pages = await Read(SeedLayout.PrintLayoutPagesPath);
        var breaks = await Read(SeedLayout.PrintLayoutBreaksPath);

        return editions is null || pages is null || breaks is null ? null : PrintLayoutSeed.Parse(editions, pages, breaks);
    }

    public async Task<SeedStepReport> ImportAsync(bool mirror, SeedLayout? layout, IProgress<string>? progress, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var changed = new List<int>();
        var report = await ImportAsync(connection, transaction, layout, mirror, progress, token, changed);

        transaction.Commit();
        changed.ForEach(id => _cache?.Invalidate(id));
        _logger.LogInformation("Printed edition import (mirror {Mirror}): {Counts}", mirror, string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));

        return report;
    }

    /// <param name="changed">Receives the ids of the editions that were written or deleted.</param>
    public async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, SeedLayout layout, bool mirror, IProgress<string>? progress,
        CancellationToken token, List<int>? changed = null)
    {
        var files = await ReadFilesAsync(layout, token);
        if (files is null)
        {
            return SeedStepReport.Skip(PrintLayoutSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        progress?.Report($"Reading seed/{SeedLayout.PrintLayoutsFolder}");
        var report = await PrintLayoutSeed.ImportAsync(connection, transaction, files, mirror, progress, changed, token);
        report.SeedVersion = (await _manifestStore.ReadAsync(layout.ManifestPath, token))?.PrintLayouts?.SeedVersion;

        return report;
    }

    /// <summary>What "Exakt wie Datei" would delete: the import itself, rolled back.</summary>
    public async Task<PrintLayoutImportPreviewResponse> PreviewAsync(SeedLayout? layout, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        var files = await ReadFilesAsync(layout, token);
        if (files is null)
        {
            return new PrintLayoutImportPreviewResponse();
        }

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var report = await PrintLayoutSeed.ImportAsync(connection, transaction, files, true, null, null, token);
        transaction.Rollback();

        return new PrintLayoutImportPreviewResponse
        {
            WouldDeleteEditions = report.Counts.GetValueOrDefault(PrintLayoutSeed.EditionsDeleted),
            WouldDeletePages = report.Counts.GetValueOrDefault(PrintLayoutSeed.PagesDeleted),
            FileEditions = files.Editions.Count,
            FilePages = files.Pages.Count,
        };
    }

    /// <summary>
    /// SeedDb and the setup page: applies the files once, only while there is no edition (a fresh database). Later runs leave the tables alone;
    /// updates come only from the maintainer import.
    /// </summary>
    public async Task<SeedStepReport> ApplyInitialSeedAsync(IDbConnection connection, IDbTransaction transaction, SeedLayout layout, CancellationToken token)
    {
        if (await PrintLayoutSeed.CountEditionsAsync(connection, transaction, token) > 0)
        {
            return SeedStepReport.Skip(PrintLayoutSeed.Kind, "import", SeedSkipReason.TablesNotEmpty);
        }

        return await ImportAsync(connection, transaction, layout, mirror: false, progress: null, token);
    }

    public async Task<SeedStepReport> ApplyInitialSeedAsync(CancellationToken token)
    {
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var report = await ApplyInitialSeedAsync(connection, transaction, CreateRepoLayout(), token);

        transaction.Commit();

        return report;
    }

    private SeedLayout RequireRepoLayout()
    {
        var unavailable = CheckAvailable();

        return unavailable is null ? CreateRepoLayout() : throw new InvalidOperationException(unavailable);
    }
}
