using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.Update;

/// <summary>Changes name and description of an own colour layer (roadmap 0044.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<UpdateColorLayerRequest, ColorLayerResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("{id:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorLayerResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Changes name and description. Only the creator; maintainers get 403 too.");
    }

    public override async Task HandleAsync(UpdateColorLayerRequest req, CancellationToken ct)
    {
        var result = await _service.UpdateLayerAsync(UserId, req, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.ResponseAsync((await _service.GetAsync(Viewer, result.Id, ct))!, StatusCodes.Status200OK, ct);
    }
}

public sealed class Validator : Validator<UpdateColorLayerRequest>
{
    public Validator()
    {
        Include(new UpdateColorLayerRequestValidator());
    }
}
