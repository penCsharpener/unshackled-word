using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Abstractions.Step;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Macula;
using UnshackledWord.Seeding.StepBible;

namespace UnshackledWord.Tooling.SeedDb.Tests.Services.StepBible;

/// <summary>Roadmap 0025 review: the word editions are rebuilt only after a Greek import or when they are missing, not on every SeedDb run.</summary>
public class StepDataBibleTextImporterTests
{
    private readonly IStepGreekWordsRepository _greek = Substitute.For<IStepGreekWordsRepository>();

    private StepDataBibleTextImporter NewImporter()
    {
        var fileService = Substitute.For<IFileService>();
        var reader = Substitute.For<IDbReader>();
        return new StepDataBibleTextImporter(
            new StepGithubDownloader(new HttpClient(), fileService, Options.Create(new AppSettings())),
            new StepGreekFileStrategy(reader, fileService, _greek, NullLogger<StepGreekFileStrategy>.Instance),
            new StepHebrewFileStrategy(reader, fileService, Substitute.For<IStepHebrewWordsRepository>(), NullLogger<StepHebrewFileStrategy>.Instance),
            _greek,
            Substitute.For<IStepHebrewWordsRepository>(),
            new StepImportResult(),
            NullLogger<StepDataBibleTextImporter>.Instance);
    }

    [Fact]
    public async Task SkippedImport_WithEditions_DoesNotRefresh()
    {
        _greek.EditionsMissingAsync(Arg.Any<CancellationToken>()).Returns(false);

        await NewImporter().RefreshGreekEditionsIfNeededAsync(0, TestContext.Current.CancellationToken);

        await _greek.DidNotReceive().RefreshEditionsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InsertedWords_Refresh()
    {
        await NewImporter().RefreshGreekEditionsIfNeededAsync(142_095, TestContext.Current.CancellationToken);

        await _greek.Received(1).RefreshEditionsAsync(Arg.Any<CancellationToken>());
        await _greek.DidNotReceive().EditionsMissingAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SkippedImport_WithoutEditions_RefreshesToHeal()
    {
        _greek.EditionsMissingAsync(Arg.Any<CancellationToken>()).Returns(true);

        await NewImporter().RefreshGreekEditionsIfNeededAsync(0, TestContext.Current.CancellationToken);

        await _greek.Received(1).RefreshEditionsAsync(Arg.Any<CancellationToken>());
    }

    // Roadmap 0033 review: the MACULA tokens are re-aligned after a STEP import that inserted words, and only then.
    private readonly IMaculaTokenRepository _macula = Substitute.For<IMaculaTokenRepository>();

    private MaculaAlignmentService NewAlignment() => new(_macula, NullLogger<MaculaAlignmentService>.Instance);

    [Fact]
    public async Task InsertedWords_RealignMacula()
    {
        var result = new StepImportResult { InsertedHebrewWords = 1 };
        _macula.HasTokensAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        var ran = await StepDataBibleTextImporter.RealignMaculaIfNeededAsync(result, NewAlignment(), null, TestContext.Current.CancellationToken);

        ran.ShouldBeTrue();
        await _macula.Received(1).HasTokensAsync(MaculaLanguages.Greek, Arg.Any<CancellationToken>());
        await _macula.Received(1).HasTokensAsync(MaculaLanguages.Hebrew, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SkippedImport_DoesNotRealignMacula()
    {
        var ran = await StepDataBibleTextImporter.RealignMaculaIfNeededAsync(new StepImportResult(), NewAlignment(), null, TestContext.Current.CancellationToken);

        ran.ShouldBeFalse();
        await _macula.DidNotReceive().HasTokensAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WithoutAlignmentService_DoesNotRealign()
    {
        var result = new StepImportResult { InsertedGreekWords = 1 };

        (await StepDataBibleTextImporter.RealignMaculaIfNeededAsync(result, null, null, TestContext.Current.CancellationToken)).ShouldBeFalse();
    }
}
