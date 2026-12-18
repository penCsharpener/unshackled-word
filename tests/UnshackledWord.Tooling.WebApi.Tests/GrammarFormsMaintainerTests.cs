using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.ExportSeed;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;
using StartEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.StartRebuild.Endpoint;
using StatusEndpoint = UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.GetStatus.Endpoint;

namespace UnshackledWord.Tooling.WebApi.Tests;

/// <summary>Roadmap 0037.1f: maintainer endpoints of the forms rebuild (login required, 409 while a rebuild runs, status mapping).</summary>
public class GrammarFormsMaintainerTests
{
    private readonly IGrammarFormsRepository _repository = Substitute.For<IGrammarFormsRepository>();
    private readonly SeedJobRunner _runner = new(new SeedExportCoordinator(), TimeProvider.System, NullLogger<SeedJobRunner>.Instance);

    [Theory]
    [InlineData(typeof(StartEndpoint))]
    [InlineData(typeof(StatusEndpoint))]
    public void Endpoints_RequireLogin(Type endpoint) =>
        endpoint.GetCustomAttributes(typeof(RequiresLoginAttribute), true).ShouldNotBeEmpty();

    [Fact]
    public async Task Start_WhenLockHeldElsewhere_Answers409AndStartsNoJob()
    {
        _repository.IsRebuildLockHeldAsync(Arg.Any<CancellationToken>()).Returns(true);
        var endpoint = Factory.Create<StartEndpoint>(_runner, new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _repository);

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);
        _runner.Snapshot().ShouldBeNull();
    }

    [Fact]
    public async Task Status_MapsRunsAndCounts()
    {
        var started = DateTimeOffset.UtcNow;
        _repository.GetRecentRunsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
        [
            new GrammarFormsRunRow(3, "all", started, null, null, null, null, null),
            new GrammarFormsRunRow(2, "all", started, started, 10, 100, 1, null),
            new GrammarFormsRunRow(1, "all", started, started, null, null, null, "boom")
        ]);
        _repository.GetCountsAsync(Arg.Any<CancellationToken>()).Returns(new GrammarFormsCounts(10, [new GrammarFormsCorpusCount("nt", "confirmed", 100)]));
        _repository.IsRebuildLockHeldAsync(Arg.Any<CancellationToken>()).Returns(true);
        var endpoint = Factory.Create<StatusEndpoint>(_runner, _repository);

        await endpoint.HandleAsync(CancellationToken.None);

        var response = endpoint.Response;
        response.Runs.Select(r => r.Status).ShouldBe(["running", "succeeded", "failed"]);
        response.Groups.ShouldBe(10);
        response.Corpora.Single().Rows.ShouldBe(100);
        response.Running.ShouldBeTrue();
    }
}
