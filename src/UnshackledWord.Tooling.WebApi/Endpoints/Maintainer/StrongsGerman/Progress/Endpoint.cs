using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.StrongsGerman;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.StrongsGerman.Progress;

/// <summary>Progress of the German Strong's texts (roadmap 0036.2): translatable, approved, proposed, rejected and outstanding texts per kind and in total.</summary>
[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<StrongsGermanProgressResponse>
{
    private readonly StrongsGermanRunRepository _repository;

    public Endpoint(StrongsGermanRunRepository repository)
    {
        _repository = repository;
    }

    public override void Configure()
    {
        Get("strongs-german/progress");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Progress of the German Strong's texts per kind (lexicon, derivation, strongsDef) and in total: translatable (English text not empty; dictionary kinds per base key a lexicon entry refers to), approved, proposed (awaiting review), rejected (no row, rejected by a run's validator) and outstanding.");
    }

    public override async Task HandleAsync(CancellationToken ct) => await Send.OkAsync(await _repository.GetProgressAsync(ct), ct);
}
