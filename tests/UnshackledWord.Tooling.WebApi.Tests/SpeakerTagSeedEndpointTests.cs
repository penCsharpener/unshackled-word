using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UnshackledWord.Application.Abstractions;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.Models.Settings;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed;
using UnshackledWord.Infrastructure.Seed.Speakers;
using UnshackledWord.Infrastructure.Services;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.ExportSeed;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;
using ExportEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerTagSeed.Export.Endpoint;
using ImportEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerTagSeed.Import.Endpoint;
using PreviewEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerTagSeed.ImportPreview.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0041.9: the three speaker seed endpoints are Admin/Maintainer only; 202 with job, 409 while busy, 422 without an assets folder.</summary>
public class SpeakerTagSeedEndpointTests : IDisposable
{
    private readonly SeedJobRunner _runner = new(new SeedExportCoordinator(), TimeProvider.System, NullLogger<SeedJobRunner>.Instance);
    private readonly string _assets = Path.Combine(Path.GetTempPath(), "speaker-seed-endpoint-" + Guid.NewGuid().ToString("N"));

    public SpeakerTagSeedEndpointTests()
    {
        Directory.CreateDirectory(_assets);
    }

    public void Dispose() => Directory.Delete(_assets, true);

    private SpeakerTagSeedService Service(string assetsPath)
    {
        var fileService = new FileService();
        var settings = new DatabaseSeedSettings { SolutionAssetsPath = assetsPath, SolutionTempPath = _assets };

        return new SpeakerTagSeedService(Substitute.For<IDbConnectionFactory>(), fileService, new SeedManifestStore(fileService),
            Options.Create(new AppSettings { DatabaseSeeding = settings }), NullLogger<SpeakerTagSeedService>.Instance);
    }

    private static IServiceScopeFactory Scopes(SpeakerTagSeedService service) =>
        new ServiceCollection().AddSingleton(service).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    [Fact]
    public void AllEndpoints_RequireLogin_AndOnlyAdminAndMaintainerPass()
    {
        var service = Service(_assets);
        var endpoints = new BaseEndpoint[]
        {
            Factory.Create<ExportEndpoint>(_runner, Scopes(service)),
            Factory.Create<ImportEndpoint>(_runner, Scopes(service)),
            Factory.Create<PreviewEndpoint>(service),
        };

        foreach (var endpoint in endpoints)
        {
            endpoint.GetType().GetCustomAttributes(inherit: true).Select(a => a.GetType().Name).ShouldContain("RequiresLoginAttribute");
            endpoint.Definition.AllowedRoles!.OrderBy(r => r).ShouldBe(new[] { AppRoles.Admin, AppRoles.Maintainer }.OrderBy(r => r));
        }
    }

    [Fact]
    public async Task ExportAndImport_Answer202WithTheirJob()
    {
        var export = Factory.Create<ExportEndpoint>(_runner, Scopes(Service(_assets)));
        await export.HandleAsync(CancellationToken.None);
        export.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status202Accepted);
        (export.Response.Operation, export.Response.Kind).ShouldBe(("speakerTagsSeedExport", "speaker-tags"));
    }

    [Fact]
    public async Task ExportAndImport_WhileAJobRuns_Answer409()
    {
        var gate = new TaskCompletionSource();
        _runner.TryStart("other", "all", async (_, _) => { await gate.Task; return new SeedJobResult(); }).ShouldNotBeNull();
        var scopes = Scopes(Service(_assets));

        var export = Factory.Create<ExportEndpoint>(_runner, scopes);
        await export.HandleAsync(CancellationToken.None);
        var import = Factory.Create<ImportEndpoint>(_runner, scopes);
        await import.HandleAsync(CancellationToken.None);

        export.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        import.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        gate.SetResult();
    }

    [Fact]
    public async Task AllEndpoints_WithoutAssetsFolder_Answer422()
    {
        var service = Service(Path.Combine(_assets, "missing"));

        var export = Factory.Create<ExportEndpoint>(_runner, Scopes(service));
        await export.HandleAsync(CancellationToken.None);
        var import = Factory.Create<ImportEndpoint>(_runner, Scopes(service));
        await import.HandleAsync(CancellationToken.None);
        var preview = Factory.Create<PreviewEndpoint>(service);
        await preview.HandleAsync(CancellationToken.None);

        export.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status422UnprocessableEntity);
        import.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status422UnprocessableEntity);
        preview.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status422UnprocessableEntity);
    }

    [Fact]
    public async Task Preview_WithoutFiles_SaysThereIsNoSeed()
    {
        var preview = Factory.Create<PreviewEndpoint>(Service(_assets));

        await preview.HandleAsync(CancellationToken.None);

        (preview.Response.Skipped, preview.Response.Reason).ShouldBe((true, SeedSkipReason.NoSeed));
    }
}
