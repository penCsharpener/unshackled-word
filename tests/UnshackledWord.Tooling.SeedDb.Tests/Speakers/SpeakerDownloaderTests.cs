using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Seeding.Speakers;

namespace UnshackledWord.Tooling.SeedDb.Tests.Speakers;

public sealed class SpeakerDownloaderTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("speakers").FullName;
    private readonly Handler _handler = new();

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private sealed class Handler : HttpMessageHandler
    {
        public List<string> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("x") });
        }
    }

    private Task<SpeakerSourceFiles> DownloadAsync(string quotations, string glyssen)
    {
        var settings = new AppSettings
        {
            DatabaseSeeding = new DatabaseSeedSettings
            {
                SolutionTempPath = _temp,
                Speakers = new SpeakerSourceSettings { QuotationsCommit = quotations, GlyssenCommit = glyssen },
            },
        };
        var downloader = new SpeakerDownloader(new HttpClient(_handler), new FileService(), Options.Create(settings), NullLogger<SpeakerDownloader>.Instance);
        return downloader.DownloadAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Cached_files_are_reused_and_a_new_commit_downloads_its_source_only()
    {
        var files = await DownloadAsync("a", "b");
        await DownloadAsync("a", "b");

        _handler.Requested.Count.ShouldBe(3);
        File.Exists(files.WordsPath).ShouldBeTrue();

        await DownloadAsync("a", "c");

        _handler.Requested.Count.ShouldBe(4);
        _handler.Requested[^1].ShouldContain("/c/");
    }
}
