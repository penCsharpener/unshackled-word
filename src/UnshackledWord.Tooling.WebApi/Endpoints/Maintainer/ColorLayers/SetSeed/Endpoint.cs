using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.ColorLayers.SetSeed;

/// <summary>Picks a colour layer for the seed (roadmap 0044.11).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<SetColorLayerSeedRequest, ColorLayerResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("colorLayers/{id:int}/seed");
        Group<Maintainer.RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<ColorLayerResponse>(200).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Picks a colour layer for the seed export or takes it out. A hidden layer may be picked, but is not exported while it is hidden.");
    }

    public override async Task HandleAsync(SetColorLayerSeedRequest req, CancellationToken ct)
    {
        NoStore();
        var result = await _service.SetInSeedAsync(req, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.ResponseAsync((await _service.GetAsync(Viewer, result.Id, ct))!, StatusCodes.Status200OK, ct);
    }
}
