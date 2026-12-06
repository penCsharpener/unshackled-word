using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.Composition;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.CompositionSeed.ImportPreview;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<SeedStepReport>
{
    private readonly CompositionSeedService _service;

    public Endpoint(CompositionSeedService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("composition/seed/import/preview");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of the word composition seed import (roadmap 0034.14): the same import as POST composition/seed/import in a transaction that is rolled back, so nothing is written. `counts` show `inserted`, `updated`, `unchanged`, `keptHuman`, `keptHigher`, `proposalsInserted`, `proposalsKept`, `keptLocalProposal`, `skippedProposal`, `skipped`, `unknownKeys`; `lists.skippedRows` the dropped lines. `skipped: true` with reason `noSeed` when the files do not exist. 422 when the assets folder is not reachable.");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var unavailable = _service.CheckAvailable();

        if (unavailable is not null)
        {
            AddError(unavailable);
            await Send.ErrorsAsync(StatusCodes.Status422UnprocessableEntity, ct);

            return;
        }

        await Send.OkAsync(await _service.ImportAsync(true, null, null, ct), ct);
    }
}
