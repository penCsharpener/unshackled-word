using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.GrammarForms;

/// <summary>
/// The seed file <c>assets/seed/grammar/form-additions.csv</c> of the added forms (roadmap 0037.6b): export with the <c>grammarFormAdditions</c> manifest part and import
/// (SeedDb verb, setup step, maintainer job "Importe"), with a dry run for the preview. The database logic lives in <see cref="GrammarFormAdditionsSeed"/>.
/// </summary>
public sealed class GrammarFormAdditionsSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly SeedManifestStore _manifestStore;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<GrammarFormAdditionsSeedService> _logger;

    public GrammarFormAdditionsSeedService(IDbConnectionFactory factory, IFileService fileService, SeedManifestStore manifestStore, IOptions<AppSettings> options,
        ILogger<GrammarFormAdditionsSeedService> logger)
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

    /// <summary>Writes every added form to <c>grammar/form-additions.csv</c> and the <c>grammarFormAdditions</c> part of <c>manifest.json</c>.</summary>
    public async Task<SeedStepReport> ExportAsync(IDbConnection connection, IDbTransaction? transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        progress?.Report("Exporting the added forms");
        var lines = await GrammarFormAdditionsSeed.ReadAsync(connection, transaction, token);
        var (bytes, hash) = GrammarFormAdditionsSeed.Serialize(lines);

        var path = layout.Resolve(SeedLayout.GrammarFormAdditionsPath);
        _fileService.CreateDirectoryIfNotExists(Path.GetDirectoryName(path)!);
        await _fileService.WriteAllBytesAsync(path, bytes, token);

        List<SeedFileEntry> entries = [new() { Path = SeedLayout.GrammarFormAdditionsPath, Rows = lines.Count, Sha256 = hash }];
        var manifest = await _manifestStore.ReadAsync(layout.ManifestPath, token) ?? new SeedManifest();
        manifest.GrammarFormAdditions = new SeedKind { SeedVersion = SeedVersion.Compute(entries), Rows = lines.Count, Files = entries };
        await _manifestStore.WriteKeepingExportTimeAsync(layout.ManifestPath, manifest, token);

        _logger.LogInformation("Added forms seed export: {Additions} additions written", lines.Count);
        progress?.Report($"Wrote {lines.Count} added forms to seed/{SeedLayout.GrammarFormAdditionsPath}");

        return new SeedStepReport { Kind = GrammarFormAdditionsSeed.Kind, Action = "export", SeedVersion = manifest.GrammarFormAdditions.SeedVersion }
            .WithCount(GrammarFormAdditionsSeed.AdditionsCount, lines.Count)
            .WithCount(GrammarFormAdditionsSeed.ConfirmedCount, lines.Count(l => l.Status == GrammarFormAdditionStatus.Confirmed))
            .WithCount(GrammarFormAdditionsSeed.ProposedCount, lines.Count(l => l.Status == GrammarFormAdditionStatus.Proposed));
    }

    /// <summary>The lines of the seed file, or null when it does not exist.</summary>
    public async Task<List<GrammarFormAdditionSeedLine>?> ReadFileAsync(SeedLayout layout, CancellationToken token)
    {
        var path = layout.Resolve(SeedLayout.GrammarFormAdditionsPath);

        return _fileService.FileExists(path) ? GrammarFormAdditionsSeed.Parse(await File.ReadAllBytesAsync(path, token)) : null;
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
            _logger.LogInformation("Added forms seed import: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        return report;
    }

    public async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        var lines = await ReadFileAsync(layout, token);
        if (lines is null)
        {
            return SeedStepReport.Skip(GrammarFormAdditionsSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        progress?.Report($"Reading seed/{SeedLayout.GrammarFormAdditionsPath}");
        var report = await GrammarFormAdditionsSeed.ImportAsync(connection, transaction, lines, progress, token);
        report.SeedVersion = (await _manifestStore.ReadAsync(layout.ManifestPath, token))?.GrammarFormAdditions?.SeedVersion;

        return report;
    }
}
