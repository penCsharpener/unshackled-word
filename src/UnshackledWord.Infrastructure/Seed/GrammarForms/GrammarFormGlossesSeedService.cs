using System.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.GrammarForms;

/// <summary>
/// The seed file <c>assets/seed/grammar/form-glosses.csv</c> of the form glosses (roadmap 0037.8): export with the <c>grammarFormGlosses</c> manifest part and import
/// (SeedDb verb, setup step, maintainer job "Importe"), with a dry run for the preview. The database logic lives in <see cref="GrammarFormGlossesSeed"/>.
/// </summary>
public sealed class GrammarFormGlossesSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly SeedManifestStore _manifestStore;
    private readonly DatabaseSeedSettings _settings;
    private readonly ILogger<GrammarFormGlossesSeedService> _logger;

    public GrammarFormGlossesSeedService(IDbConnectionFactory factory, IFileService fileService, SeedManifestStore manifestStore, IOptions<AppSettings> options,
        ILogger<GrammarFormGlossesSeedService> logger)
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

    /// <summary>Writes every confirmed and proposed gloss (never a rejected one) to <c>grammar/form-glosses.csv</c> and the <c>grammarFormGlosses</c> part of <c>manifest.json</c>.</summary>
    public async Task<SeedStepReport> ExportAsync(IDbConnection connection, IDbTransaction? transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        progress?.Report("Exporting the form glosses");
        var lines = await GrammarFormGlossesSeed.ReadAsync(connection, transaction, token);
        var (bytes, hash) = GrammarFormGlossesSeed.Serialize(lines);

        var path = layout.Resolve(SeedLayout.GrammarFormGlossesPath);
        _fileService.CreateDirectoryIfNotExists(Path.GetDirectoryName(path)!);
        await _fileService.WriteAllBytesAsync(path, bytes, token);

        List<SeedFileEntry> entries = [new() { Path = SeedLayout.GrammarFormGlossesPath, Rows = lines.Count, Sha256 = hash }];
        var manifest = await _manifestStore.ReadAsync(layout.ManifestPath, token) ?? new SeedManifest();
        manifest.GrammarFormGlosses = new SeedKind { SeedVersion = SeedVersion.Compute(entries), Rows = lines.Count, Files = entries };
        await _manifestStore.WriteKeepingExportTimeAsync(layout.ManifestPath, manifest, token);

        _logger.LogInformation("Form glosses seed export: {Glosses} glosses written", lines.Count);
        progress?.Report($"Wrote {lines.Count} form glosses to seed/{SeedLayout.GrammarFormGlossesPath}");

        return new SeedStepReport { Kind = GrammarFormGlossesSeed.Kind, Action = "export", SeedVersion = manifest.GrammarFormGlosses.SeedVersion }
            .WithCount(GrammarFormGlossesSeed.GlossesCount, lines.Count)
            .WithCount(GrammarFormGlossesSeed.ConfirmedCount, lines.Count(l => l.Status == GrammarFormGlossesSeed.Confirmed))
            .WithCount(GrammarFormGlossesSeed.ProposedCount, lines.Count(l => l.Status == GrammarFormGlossesSeed.Proposed));
    }

    /// <summary>The lines of the seed file, or null when it does not exist.</summary>
    public async Task<List<GrammarFormGlossSeedLine>?> ReadFileAsync(SeedLayout layout, CancellationToken token)
    {
        var path = layout.Resolve(SeedLayout.GrammarFormGlossesPath);

        return _fileService.FileExists(path) ? GrammarFormGlossesSeed.Parse(await File.ReadAllBytesAsync(path, token)) : null;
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
            _logger.LogInformation("Form glosses seed import: {Counts}", string.Join(", ", report.Counts.Select(kv => $"{kv.Key}={kv.Value}")));
        }

        return report;
    }

    public async Task<SeedStepReport> ImportAsync(IDbConnection connection, IDbTransaction transaction, SeedLayout layout, IProgress<string>? progress, CancellationToken token)
    {
        var lines = await ReadFileAsync(layout, token);
        if (lines is null)
        {
            return SeedStepReport.Skip(GrammarFormGlossesSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        progress?.Report($"Reading seed/{SeedLayout.GrammarFormGlossesPath}");
        var report = await GrammarFormGlossesSeed.ImportAsync(connection, transaction, lines, progress, token);
        report.SeedVersion = (await _manifestStore.ReadAsync(layout.ManifestPath, token))?.GrammarFormGlosses?.SeedVersion;

        return report;
    }
}
