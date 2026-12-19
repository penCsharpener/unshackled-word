using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.Maintainer;
using UnshackledWord.Infrastructure.Seed.GrammarForms;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.GrammarAdditionsSeed.ImportPreview;

[RequiresLogin]
public sealed class Endpoint : EndpointWithoutRequest<SeedStepReport>
{
    private readonly GrammarFormAdditionsSeedService _service;

    public Endpoint(GrammarFormAdditionsSeedService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("grammar-forms/additions/seed/import/preview");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Summary(s => s.Summary = "Dry run of the seed import of the added forms (roadmap 0037.6b): the same import as POST grammar-forms/additions/seed/import in a transaction that is rolled back, so nothing is written. `counts` show `inserted`, `updated`, `unchanged`, `skipped`, `addedRows`; `lists.skippedRows` the dropped lines. `skipped: true` with reason `noSeed` when the file does not exist. 422 when the assets folder is not reachable.");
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
