using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Lxx;
using UnshackledWord.Application.Features.Macula;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Seeding.Macula;

namespace UnshackledWord.Tooling.SeedDb.Tests.Macula;

public class MaculaImporterTests
{
    [Fact]
    public async Task An_unchanged_commit_reloads_nothing_but_computes_the_alignment_again()
    {
        var options = Options.Create(new AppSettings { DatabaseSeeding = new DatabaseSeedSettings { SolutionTempPath = "temp", SolutionAssetsPath = "assets" } });
        var repository = Substitute.For<IMaculaTokenRepository>();
        repository.GetImportStateAsync(MaculaLanguages.Greek, Arg.Any<CancellationToken>())
            .Returns(new MaculaImportState(options.Value.DatabaseSeeding.Macula.GreekCommit, MaculaColumns.Greek));
        repository.GetImportStateAsync(MaculaLanguages.Hebrew, Arg.Any<CancellationToken>())
            .Returns(new MaculaImportState(options.Value.DatabaseSeeding.Macula.HebrewCommit, MaculaColumns.Hebrew));
        repository.HasTokensAsync(MaculaLanguages.Hebrew, Arg.Any<CancellationToken>()).Returns(true);
        repository.GetAlignmentTokensAsync(MaculaLanguages.Hebrew, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        repository.GetAlignmentTokensAsync(MaculaLanguages.Hebrew, 25, Arg.Any<CancellationToken>()).Returns([new MaculaAlignToken("o250010010141", 1, 1, 14, "לָמַֽס")]);
        repository.GetStepWordsAsync(MaculaLanguages.Hebrew, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        repository.GetStepWordsAsync(MaculaLanguages.Hebrew, 25, Arg.Any<CancellationToken>()).Returns([new StepAlignWord(265115, 1, 1, "לָמַֽס׃ ס")]);
        using var http = new HttpClient();
        var files = Substitute.For<IFileService>();
        var importer = new MaculaImporter(new MaculaDownloader(http, files, options, NullLogger<MaculaDownloader>.Instance), repository,
            new MaculaAlignmentService(repository, NullLogger<MaculaAlignmentService>.Instance), NewEquivalents(), options, NullLogger<MaculaImporter>.Instance);

        await importer.Run(TestContext.Current.CancellationToken);

        files.ReceivedCalls().ShouldBeEmpty();
        await repository.DidNotReceive().ReplaceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<MaculaToken>>(), Arg.Any<CancellationToken>());
        await repository.Received(1).SetStepWordIdsAsync(MaculaLanguages.Hebrew, Arg.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(new[] { "o250010010141" })),
            Arg.Is<IReadOnlyList<int?>>(ids => ids.SequenceEqual(new int?[] { 265115 })), Arg.Any<CancellationToken>());
        await repository.DidNotReceive().RefreshLxxSourceAsync(Arg.Any<IReadOnlyList<MaculaToken>>(), Arg.Any<CancellationToken>());
        await _equivalents.Received(1).HasInputAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unchanged_commit_with_older_columns_fills_them_from_the_tsv_without_the_trees()
    {
        var temp = Directory.CreateTempSubdirectory("macula-importer-");
        try
        {
            var options = Options.Create(new AppSettings
            {
                DatabaseSeeding = new DatabaseSeedSettings
                {
                    SolutionTempPath = temp.FullName,
                    SolutionAssetsPath = "assets",
                    Macula = new MaculaSettings { GreekCommit = "g1", HebrewCommit = "h1" },
                },
            });
            var settings = options.Value.DatabaseSeeding.Macula;
            WriteCachedTsv(temp.FullName, MaculaLanguages.Greek, settings.GreekTsvPath, "");
            WriteCachedTsv(temp.FullName, MaculaLanguages.Hebrew, settings.HebrewTsvPath,
                "xml:id\tref\tclass\ttext\tgreek\tgreekstrong\tsubjref\tparticipantref\no010010010012\tGEN 1:1!1\tnoun\tרֵאשִׁית\tἀρξῇ\t746\t\t\n");
            await File.WriteAllTextAsync(Path.Combine(temp.FullName, "SeedData", "Macula", "commit.txt"),
                $"greek={settings.GreekCommit}\nhebrew={settings.HebrewCommit}\n", TestContext.Current.CancellationToken);
            var repository = Substitute.For<IMaculaTokenRepository>();
            repository.GetImportStateAsync(MaculaLanguages.Greek, Arg.Any<CancellationToken>()).Returns(new MaculaImportState(settings.GreekCommit, 1));
            repository.GetImportStateAsync(MaculaLanguages.Hebrew, Arg.Any<CancellationToken>()).Returns(new MaculaImportState(settings.HebrewCommit, 1));
            // Any download would fail: the handler refuses every request.
            using var http = new HttpClient(new NoNetwork());
            var importer = new MaculaImporter(new MaculaDownloader(http, new FileService(), options, NullLogger<MaculaDownloader>.Instance), repository,
                new MaculaAlignmentService(repository, NullLogger<MaculaAlignmentService>.Instance), NewEquivalents(), options, NullLogger<MaculaImporter>.Instance);

            await importer.Run(TestContext.Current.CancellationToken);

            await repository.Received(1).RefreshLxxSourceAsync(
                Arg.Is<IReadOnlyList<MaculaToken>>(t => t.Count == 1 && t[0].Id == "o010010010012" && t[0].Greek == "ἀρξῇ" && t[0].GreekStrongs == "746"), Arg.Any<CancellationToken>());
            await repository.DidNotReceive().ReplaceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<MaculaToken>>(), Arg.Any<CancellationToken>());
            await _equivalents.Received(1).HasInputAsync(Arg.Any<CancellationToken>());
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private readonly ILxxEquivalentRepository _equivalents = Substitute.For<ILxxEquivalentRepository>();

    private LxxEquivalentService NewEquivalents() => new(_equivalents, NullLogger<LxxEquivalentService>.Instance);

    private static void WriteCachedTsv(string temp, string language, string tsvPath, string content)
    {
        var directory = Directory.CreateDirectory(Path.Combine(temp, "SeedData", "Macula", language));
        File.WriteAllText(Path.Combine(directory.FullName, Path.GetFileName(tsvPath)), content);
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new InvalidOperationException($"Unexpected download: {request.RequestUri}");
    }
}
