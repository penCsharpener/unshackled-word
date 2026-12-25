using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.PrintLayouts;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.PrintLayoutsSeed.ImportPreview;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<PrintLayoutImportPreviewResponse>
{
    private readonly PrintLayoutSeedService _service;

    public Endpoint(PrintLayoutSeedService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("print-layouts/import/preview");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of the import of the printed editions with \"Exakt wie Datei\" (roadmap 0040.14): `wouldDeleteEditions` and `wouldDeletePages`, plus `fileEditions` and `filePages` (omitted without the files). Writes nothing. 422 when the assets folder is not reachable.");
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

        await Send.OkAsync(await _service.PreviewAsync(null, ct), ct);
    }
}
