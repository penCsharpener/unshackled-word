using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.Lxx.Review;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.Lxx.GetCoverage;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<LxxCoverageResponse>
{
    private readonly ILxxReviewRepository _repository;

    public Endpoint(ILxxReviewRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get("lxx/coverage");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "LXX tagging coverage for the bulk tab on Wartung: per book (1..39) and Rahlfs chapter the words, AI-tagged words (open AI proposal or AI-sourced tag, not confirmed) and confirmed words.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        var rows = await _repository.GetCoverageAsync(ct);

        await Send.OkAsync(new LxxCoverageResponse
        {
            Chapters = rows.Select(r => new LxxCoverageChapterResponse
            {
                BibleBookId = r.BibleBookId,
                Chapter = r.Chapter,
                Units = r.Units,
                Words = r.Words,
                AiTagged = r.AiTagged,
                Confirmed = r.Confirmed,
            }).ToList(),
        }, ct);
    }
}
