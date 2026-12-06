using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.StrongsGerman;

/// <summary>
/// The seed file <c>assets/seed/strongs-german/texts.csv</c> of the German Strong's texts (roadmap 0036): export with the <c>strongsGerman</c> manifest part and import
/// (SeedDb verb, setup step, maintainer job "Importe"), with a dry run for the preview. The database logic lives in <see cref="StrongsGermanSeed"/>.
/// </summary>
public sealed class StrongsGermanSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly SeedManifestStore _manifestStore;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<StrongsGermanSeedService> _logger;

    public StrongsGermanSeedService(IDbConnectionFactory factory, IFileService fileService, SeedManifestStore manifestStore, IOptions<AppSettings> options,
        ILogger<StrongsGermanSeedService> logger)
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

    /// <summary>Writes every text (approved and proposed) to <c>strongs-german/texts.csv</c> and the <c>strongsGerman</c> part of <c>manifest.json</c>.</summary>
    public async Task<SeedStepReport> ExportAsync(IDbConnection connection, IDbTransaction? transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        progress?.Report("Exporting the German Strong's texts (approved and proposed)");
        var lines = await StrongsGermanSeed.ReadAsync(connection, transaction, token);
        var (bytes, hash) = StrongsGermanSeed.Serialize(lines);

        var path = layout.Resolve(SeedLayout.StrongsGermanTextsPath);
        _fileService.CreateDirectoryIfNotExists(Path.GetDirectoryName(path)!);
        await _fileService.WriteAllBytesAsync(path, bytes, token);

        List<SeedFileEntry> entries = [new() { Path = SeedLayout.StrongsGermanTextsPath, Rows = lines.Count, Sha256 = hash }];
        var manifest = await _manifestStore.ReadAsync(layout.ManifestPath, token) ?? new SeedManifest();
        manifest.StrongsGerman = new SeedKind { SeedVersion = SeedVersion.Compute(entries), Rows = lines.Count, Files = entries };
        await _manifestStore.WriteKeepingExportTimeAsync(layout.ManifestPath, manifest, token);

        _logger.LogInformation("German Strong's texts seed export: {Texts} texts written", lines.Count);
        progress?.Report($"Wrote {lines.Count} German Strong's texts to seed/{SeedLayout.StrongsGermanTextsPath}");

        return new SeedStepReport { Kind = StrongsGermanSeed.Kind, Action = "export", SeedVersion = manifest.StrongsGerman.SeedVersion }
            .WithCount(StrongsGermanSeed.TextsCount, lines.Count);
    }

    /// <summary>The lines of the seed file, or null when it does not exist.</summary>
    public async Task<List<StrongsGermanSeedLine>?> ReadFileAsync(SeedLayout layout, CancellationToken token)
    {
        var path = layout.Resolve(SeedLayout.StrongsGermanTextsPath);

        return _fileService.FileExists(path) ? StrongsGermanSeed.Parse(await File.ReadAllBytesAsync(path, token)) : null;
    }

    /// <summary>Imports the file; <paramref name="dryRun"/> runs the same import and rolls it back, so the report shows what would change.</summary>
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
            _logger.LogInformation("German Strong's texts seed import: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        return report;
    }

    public async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        var lines = await ReadFileAsync(layout, token);
        if (lines is null)
        {
            return SeedStepReport.Skip(StrongsGermanSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        progress?.Report($"Reading seed/{SeedLayout.StrongsGermanTextsPath}");
        var report = await StrongsGermanSeed.ImportAsync(connection, transaction, lines, progress, token);
        report.SeedVersion = (await _manifestStore.ReadAsync(layout.ManifestPath, token))?.StrongsGerman?.SeedVersion;

        return report;
    }
}
