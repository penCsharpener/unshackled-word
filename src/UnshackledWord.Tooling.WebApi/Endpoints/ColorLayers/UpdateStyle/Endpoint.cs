using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.UpdateStyle;

/// <summary>Replaces a style of an own colour layer (roadmap 0044.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<UpdateColorStyleRequest, ColorLayerResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("{id:int}/styles/{styleId:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorLayerResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Replaces name and all marks of the style (an omitted mark is removed, an omitted sortOrder stays) and answers with the layer.");
    }

    public override async Task HandleAsync(UpdateColorStyleRequest req, CancellationToken ct)
    {
        var result = await _service.UpdateStyleAsync(UserId, req, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.ResponseAsync((await _service.GetAsync(Viewer, req.Id, ct))!, StatusCodes.Status200OK, ct);
    }
}

public sealed class Validator : Validator<UpdateColorStyleRequest>
{
    public Validator()
    {
        Include(new SaveColorStyleRequestValidator());
    }
}
