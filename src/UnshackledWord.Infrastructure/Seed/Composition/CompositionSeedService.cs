using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.Composition;

/// <summary>
/// The word composition seed files <c>assets/seed/composition/checks.csv</c> and <c>links.csv</c> (roadmap 0034.4): export with the <c>composition</c> manifest part and
/// import (SeedDb verb, setup step, later the maintainer job), with a dry run for the preview. The database logic lives in <see cref="CompositionSeed"/>.
/// </summary>
public sealed class CompositionSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly SeedManifestStore _manifestStore;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<CompositionSeedService> _logger;

    public CompositionSeedService(IDbConnectionFactory factory, IFileService fileService, SeedManifestStore manifestStore, IOptions<AppSettings> options,
        ILogger<CompositionSeedService> logger)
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
        if (problem is not null)
        {
            throw new InvalidOperationException(problem);
        }

        return CreateRepoLayout();
    }

    public async Task<SeedStepReport> ExportAsync(SeedLayout? layout, IProgress<string>? progress, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        using var connection = await _factory.CreateDbConnectionAsync(token);

        return await ExportAsync(connection, null, layout, progress, token);
    }

    /// <summary>Writes every check (confirmed and proposed) to <c>composition/checks.csv</c>, every link to <c>composition/links.csv</c> and the <c>composition</c> part of <c>manifest.json</c>.</summary>
    public async Task<SeedStepReport> ExportAsync(IDbConnection connection, IDbTransaction? transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        progress?.Report("Exporting the word composition (confirmed and proposed)");
        var checks = await CompositionSeed.ReadChecksAsync(connection, transaction, token);
        var links = await CompositionSeed.ReadLinksAsync(connection, transaction, token);
        var (checkBytes, checkHash) = CompositionSeed.SerializeChecks(checks);
        var (linkBytes, linkHash) = CompositionSeed.SerializeLinks(links);

        await WriteAsync(layout, SeedLayout.CompositionChecksPath, checkBytes, token);
        await WriteAsync(layout, SeedLayout.CompositionLinksPath, linkBytes, token);

        List<SeedFileEntry> entries =
        [
            new() { Path = SeedLayout.CompositionChecksPath, Rows = checks.Count, Sha256 = checkHash },
            new() { Path = SeedLayout.CompositionLinksPath, Rows = links.Count, Sha256 = linkHash },
        ];
        var manifest = await _manifestStore.ReadAsync(layout.ManifestPath, token) ?? new SeedManifest();
        manifest.Composition = new SeedKind { SeedVersion = SeedVersion.Compute(entries), Rows = checks.Count + links.Count, Files = entries };
        await _manifestStore.WriteKeepingExportTimeAsync(layout.ManifestPath, manifest, token);

        _logger.LogInformation("Composition seed export: {Checks} checks and {Links} links written", checks.Count, links.Count);
        progress?.Report($"Wrote {checks.Count} composition checks and {links.Count} links to seed/{SeedLayout.CompositionFolder}");

        return new SeedStepReport { Kind = CompositionSeed.Kind, Action = "export", SeedVersion = manifest.Composition.SeedVersion }
            .WithCount(CompositionSeed.ChecksCount, checks.Count)
            .WithCount(CompositionSeed.LinksCount, links.Count);
    }

    private async Task WriteAsync(SeedLayout layout, string relativePath, byte[] bytes, CancellationToken token)
    {
        var path = layout.Resolve(relativePath);
        _fileService.CreateDirectoryIfNotExists(Path.GetDirectoryName(path)!);
        await _fileService.WriteAllBytesAsync(path, bytes, token);
    }

    /// <summary>The lines of the seed files, or null when neither file exists (a missing single file counts as empty).</summary>
    public async Task<(List<CompositionCheckSeedLine> Checks, List<CompositionLinkSeedLine> Links)?> ReadFilesAsync(SeedLayout layout, CancellationToken token)
    {
        var checkPath = layout.Resolve(SeedLayout.CompositionChecksPath);
        var linkPath = layout.Resolve(SeedLayout.CompositionLinksPath);
        var hasChecks = _fileService.FileExists(checkPath);
        var hasLinks = _fileService.FileExists(linkPath);
        if (!hasChecks && !hasLinks)
        {
            return null;
        }

        var checks = hasChecks ? CompositionSeed.ParseChecks(await File.ReadAllBytesAsync(checkPath, token)) : [];
        var links = hasLinks ? CompositionSeed.ParseLinks(await File.ReadAllBytesAsync(linkPath, token)) : [];

        return (checks, links);
    }

    /// <summary>Imports the files; <paramref name="dryRun"/> runs the same import and rolls it back, so the report shows what would change.</summary>
    public async Task<SeedStepReport> ImportAsync(bool dryRun, SeedLayout? layout, IProgress<string>? progress, CancellationToken token)
    {
        layout ??= RequireRepoLayout();
        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();

        var report = await ImportAsync(connection, transaction, layout, progress, token);

        if (dryRun)
        {
            transaction.Rollback();
            report.Action = "preview";
        }
        else
        {
            transaction.Commit();
            _logger.LogInformation("Composition seed import: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        return report;
    }

    public async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        var files = await ReadFilesAsync(layout, token);
        if (files is null)
        {
            return SeedStepReport.Skip(CompositionSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        progress?.Report($"Reading seed/{SeedLayout.CompositionFolder}");
        var report = await CompositionSeed.ImportAsync(connection, transaction, files.Value.Checks, files.Value.Links, progress, token);
        report.SeedVersion = (await _manifestStore.ReadAsync(layout.ManifestPath, token))?.Composition?.SeedVersion;

        return report;
    }
}
