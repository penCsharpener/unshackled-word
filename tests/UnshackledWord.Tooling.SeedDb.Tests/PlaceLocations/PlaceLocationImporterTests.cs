using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using UnshackledWord.Application.Features.PlaceLocations;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Seeding.PlaceLocations;
using UnshackledWord.Seeding.StepBible;

namespace UnshackledWord.Tooling.SeedDb.Tests.PlaceLocations;

public sealed class PlaceLocationImporterTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("places").FullName;
    private readonly IGeoPlaceRepository _repository = Substitute.For<IGeoPlaceRepository>();
    private readonly Handler _handler = new();
    private GeoImportKey? _stored;
    private GeoImportCounts? _counts;
    private IReadOnlyList<GeoPlace> _places = [];
    private IReadOnlyList<GeoPlaceVerse> _verses = [];

    public PlaceLocationImporterTests()
    {
        _repository.GetLastImportAsync(Arg.Any<CancellationToken>()).Returns(_ => _stored);
        // verse 1:1 spans two verses of the reader
        _repository.GetReaderVersesAsync(Arg.Any<CancellationToken>()).Returns(new[] { 1001001, 1001002 }.ToLookup(_ => 1001001, h => h));
        _repository.WhenForAnyArgs(r => r.ReplaceAsync(default!, default!, default!, default!, default!, default)).Do(call =>
        {
            _stored = call.ArgAt<GeoImportKey>(0);
            _counts = call.ArgAt<GeoImportCounts>(1);
            _places = call.ArgAt<IReadOnlyList<GeoPlace>>(2);
            _verses = call.ArgAt<IReadOnlyList<GeoPlaceVerse>>(4);
        });
    }

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    /// <summary>Serves one place, Abana, with the verses of the STEP file.</summary>
    private sealed class Handler : HttpMessageHandler
    {
        public string Verses { get; set; } = "";
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            var body = request.RequestUri!.AbsolutePath.EndsWith("modern.jsonl", StringComparison.Ordinal)
                ? """{"id":"m39ac0b","friendly_id":"Barada River","coordinates_source":{"type":"wikidata"}}"""
                : $$$"""{"id":"aea17b7","friendly_id":"Abana","url_slug":"abana","types":["river"],"linked_data":{"s3b25cf":{"id":"Abana@Gen.1.1"}},"identifications":[{"score":{"time_total":1000},"resolutions":[{"lonlat":"36.3,33.5","lonlat_type":"point","modern_basis_id":"m39ac0b"}]}],"verses":[{{{Verses}}}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private void WriteStepFile(int chapters)
    {
        var verses = Enumerable.Range(1, chapters).SelectMany(c => Enumerable.Range(1, 100).Select(v => (c, v))).ToList();
        _handler.Verses = string.Join(',', verses.Select(x => $$"""{"sort":"01{{x.c:000}}{{x.v:000}}"}"""));
        Directory.CreateDirectory(Path.Combine(_temp, "SeedData", "Step"));
        // the references are spread over two forms of the name: the lexicon keeps those of the first only
        File.WriteAllLines(Path.Combine(_temp, "SeedData", "Step", "TIPNR names.txt"),
        [
            "$========== PLACE",
            "Abana@Gen.1.1-Rev=H0071\tAbana= Near\t\t\t\t\t>\t#A river.\tPlace",
            $"– Named\tAbana@Gen.1.1-Rev\tH0071«H0071=x\tAbana\t{string.Join("; ", verses.Where(x => x.c == 1).Select(x => $"Gen.{x.c}.{x.v}"))}",
            $"– Greek\tAbana@Gen.1.1-Rev\tG0001«G0001=x\tAbana\t{string.Join("; ", verses.Where(x => x.c > 1).Select(x => $"Gen.{x.c}.{x.v}"))}",
            "– Total\tAbana\tAbana\tH0071\tGen.1.1ff",
        ]);
    }

    private Task RunAsync()
    {
        var options = Options.Create(new AppSettings
        {
            DatabaseSeeding = new DatabaseSeedSettings
            {
                SolutionTempPath = _temp,
                PlaceLocations = new PlaceLocationSettings { Commit = "abc" },
                StepBibleData = new StepBibleData { PersonPlaceFile = "Proper%20Nouns/TIPNR%20names.txt" },
            },
        });
        var files = new FileService();
        var http = new HttpClient(_handler);
        return new PlaceLocationImporter(new PlaceLocationDownloader(http, files, options, NullLogger<PlaceLocationDownloader>.Instance),
                new StepGithubDownloader(http, files, options), _repository, files, options, NullLogger<PlaceLocationImporter>.Instance)
            .Run(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Imports_all_references_and_a_second_run_changes_nothing()
    {
        WriteStepFile(chapters: 60);

        await RunAsync();
        await RunAsync();

        await _repository.ReceivedWithAnyArgs(1).ReplaceAsync(default!, default!, default!, default!, default!, default);
        _handler.Requests.ShouldBe(2);
        _counts!.Matches.ShouldBe(6_000);
        _places.ShouldHaveSingleItem().ShouldSatisfyAllConditions(p => p.Certainty.ShouldBe(GeoCertainties.Secure), p => p.ModernName.ShouldBe("Barada River"));
        _verses.Count.ShouldBe(6_001);
        _verses.Where(v => v.LxxRefId == 1001001).Select(v => v.HebRefId).ShouldBe([1001001, 1001002]);
        File.Exists(Path.Combine(_temp, "place-locations", "report.tsv")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_changed_step_file_imports_again()
    {
        WriteStepFile(chapters: 60);
        await RunAsync();
        await File.AppendAllTextAsync(Path.Combine(_temp, "SeedData", "Step", "TIPNR names.txt"), "\n", TestContext.Current.CancellationToken);

        await RunAsync();

        await _repository.ReceivedWithAnyArgs(2).ReplaceAsync(default!, default!, default!, default!, default!, default);
    }

    [Fact]
    public async Task Too_few_matches_keep_the_stored_rows()
    {
        WriteStepFile(chapters: 54);

        (await Should.ThrowAsync<InvalidOperationException>(RunAsync)).Message.ShouldContain("5400");
        await _repository.DidNotReceiveWithAnyArgs().ReplaceAsync(default!, default!, default!, default!, default!, default);
    }

    [Fact]
    public async Task Without_the_step_file_the_error_names_the_step_to_run() =>
        (await Should.ThrowAsync<InvalidOperationException>(RunAsync)).Message.ShouldContain("step-lexicon");
}
