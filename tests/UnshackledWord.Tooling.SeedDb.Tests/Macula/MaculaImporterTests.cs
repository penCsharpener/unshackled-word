using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Tests.Macula;

public class MaculaImporterTests
{
    [Fact]
    public async Task An_unchanged_commit_reloads_nothing_but_computes_the_alignment_again()
    {
        var options = Options.Create(new AppSettings { DatabaseSeeding = new DatabaseSeedSettings { SolutionTempPath = "temp", SolutionAssetsPath = "assets" } });
        var repository = Substitute.For<IMaculaTokenRepository>();
        repository.GetImportedCommitAsync(MaculaLanguages.Greek, Arg.Any<CancellationToken>()).Returns(options.Value.DatabaseSeeding.Macula.GreekCommit);
        repository.GetImportedCommitAsync(MaculaLanguages.Hebrew, Arg.Any<CancellationToken>()).Returns(options.Value.DatabaseSeeding.Macula.HebrewCommit);
        repository.HasTokensAsync(MaculaLanguages.Hebrew, Arg.Any<CancellationToken>()).Returns(true);
        repository.GetAlignmentTokensAsync(MaculaLanguages.Hebrew, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        repository.GetAlignmentTokensAsync(MaculaLanguages.Hebrew, 25, Arg.Any<CancellationToken>()).Returns([new MaculaAlignToken("o250010010141", 1, 1, 14, "לָמַֽס")]);
        repository.GetStepWordsAsync(MaculaLanguages.Hebrew, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        repository.GetStepWordsAsync(MaculaLanguages.Hebrew, 25, Arg.Any<CancellationToken>()).Returns([new StepAlignWord(265115, 1, 1, "לָמַֽס׃ ס")]);
        using var http = new HttpClient();
        var files = Substitute.For<IFileService>();
        var importer = new MaculaImporter(new MaculaDownloader(http, files, options, NullLogger<MaculaDownloader>.Instance), repository,
            new MaculaAlignmentService(repository, NullLogger<MaculaAlignmentService>.Instance), options, NullLogger<MaculaImporter>.Instance);

        await importer.Run(TestContext.Current.CancellationToken);

        files.ReceivedCalls().ShouldBeEmpty();
        await repository.DidNotReceive().ReplaceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<MaculaToken>>(), Arg.Any<CancellationToken>());
        await repository.Received(1).SetStepWordIdsAsync(MaculaLanguages.Hebrew, Arg.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(new[] { "o250010010141" })),
            Arg.Is<IReadOnlyList<int?>>(ids => ids.SequenceEqual(new int?[] { 265115 })), Arg.Any<CancellationToken>());
    }
}
