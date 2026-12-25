using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;

namespace UnshackledWord.Infrastructure.Seed.Speakers;

/// <summary>Reads <c>assets/seed/speakers</c> and applies it in one transaction (roadmap 0041.2). The database logic lives in <see cref="SpeakerSeed"/>.</summary>
public sealed class SpeakerSeedService
{
    private readonly IDbConnectionFactory _factory;
    private readonly IFileService _fileService;
    private readonly DatabaseSeedSettings _settings;

    public SpeakerSeedService(IDbConnectionFactory factory, IFileService fileService, IOptions<AppSettings> options)
    {
        _factory = factory;
        _fileService = fileService;
        _settings = options.Value.DatabaseSeeding ?? new DatabaseSeedSettings();
    }

    public async Task<SeedStepReport> ImportAsync(SeedLayout? layout, CancellationToken token)
    {
        layout ??= new SeedLayout(_fileService, _settings);
        var speakerPath = layout.Resolve(SeedLayout.SpeakersPath);
        var sourceNamePath = layout.Resolve(SeedLayout.SpeakerSourceNamesPath);
        if (!_fileService.FileExists(speakerPath) || !_fileService.FileExists(sourceNamePath))
        {
            return SeedStepReport.Skip(SpeakerSeed.Kind, "import", SeedSkipReason.NoSeed);
        }

        var speakers = SpeakerSeed.ParseSpeakers(await File.ReadAllBytesAsync(speakerPath, token));
        var sourceNames = SpeakerSeed.ParseSourceNames(await File.ReadAllBytesAsync(sourceNamePath, token));

        using var connection = await _factory.CreateDbConnectionAsync(token);
        using var transaction = connection.BeginTransaction();
        var report = await SpeakerSeed.ImportAsync(connection, transaction, speakers, sourceNames, token);
        transaction.Commit();

        return report;
    }
}
