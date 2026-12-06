using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Composition;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionCoverage.GetStatus;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<CompositionCoverageResponse>
{
    private readonly CompositionCoverageRepository _repository;

    public Endpoint(CompositionCoverageRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get("composition/status");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Word composition coverage (roadmap 0034.14) per lexicon language (greek, hebrew, aramaic): `links` (confirmed check with parts), `primitive`, `foreign`, `unknown` (confirmed), `proposed` (no confirmed check but an open proposal) and `unchecked`; the six add up to `lexicon`. `openProposals` counts every entry with a proposal, also those with a confirmed check. `sources` gives confirmed and proposed check rows per source (text-parse, vocab, ai, human). `checkKeysOutsideLexicon` counts check rows whose key is not in the lexicon (listed in data quality group Wortbildung).");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        await Send.OkAsync(await _repository.GetAsync(ct), ct);
    }
}
