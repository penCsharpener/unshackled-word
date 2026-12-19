using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.GrammarForms;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SeedAdmin;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarForms.GetStatus;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<GrammarFormsStatusResponse>
{
    public const int RunCount = 5;

    private readonly SeedJobRunner _runner;
    private readonly IGrammarFormsRepository _repository;

    public Endpoint(SeedJobRunner runner, IGrammarFormsRepository repository)
    {
        _runner = runner;
        _repository = repository;
    }

    public override void Configure()
    {
        Get("grammar-forms/status");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "The last five forms rebuild runs (newest first), group count, row counts per corpus and status, whether a rebuild runs, and the running or last job of this process (poll this while a rebuild runs).");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var runs = await _repository.GetRecentRunsAsync(RunCount, ct);
        var counts = await _repository.GetCountsAsync(ct);
        var job = _runner.Snapshot();
        var jobOfOurs = job is { Operation: StartGrammarFormsRebuildResponse.Operation } ? job : null;

        await Send.OkAsync(new GrammarFormsStatusResponse
        {
            Runs = runs.Select(ToResponse).ToList(),
            Groups = counts.Groups,
            Corpora = counts.Corpora.Select(c => new GrammarFormsCorpusCountResponse { Corpus = c.Corpus, Status = c.Status, Rows = c.Rows }).ToList(),
            Running = jobOfOurs?.Status == SeedJobResponse.Running || await _repository.IsRebuildLockHeldAsync(ct),
            Stale = await _repository.IsLxxStaleAsync(ct),
            Job = jobOfOurs
        }, ct);
    }

    private static GrammarFormsRunResponse ToResponse(GrammarFormsRunRow r) => new()
    {
        Id = r.Id,
        StartedAt = r.StartedAt,
        FinishedAt = r.FinishedAt,
        Status = r.Error is not null ? "failed" : r.FinishedAt is null ? "running" : "succeeded",
        Groups = r.Groups,
        Rows = r.Rows,
        Skipped = r.Skipped,
        Error = r.Error
    };
}
