using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.Speakers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.SpeakerTagSeed.ImportPreview;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<SeedStepReport>
{
    private readonly SpeakerTagSeedService _service;

    public Endpoint(SpeakerTagSeedService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("speakers/seed/import/preview");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of POST speakers/seed/import: the same import in a transaction that is rolled back. `skipped: true` with reason `no-seed` when no file exists, `speakers-missing` when the speaker list or source is not imported. 422 when the assets folder is not reachable.");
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
