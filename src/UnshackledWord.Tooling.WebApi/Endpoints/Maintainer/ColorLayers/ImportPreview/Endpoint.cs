using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.ColorLayers.ImportPreview;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<SeedStepReport>
{
    private readonly ColorLayerSeedService _service;

    public Endpoint(ColorLayerSeedService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("colorLayers/seed/import/preview");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of POST colorLayers/seed/import: the same import in a transaction that is rolled back. `skipped: true` with reason `no-seed` when no file exists, `no-words` when the files hold layers but the STEP or Elberfelder text is not imported. 422 when the assets folder is not reachable.");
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
