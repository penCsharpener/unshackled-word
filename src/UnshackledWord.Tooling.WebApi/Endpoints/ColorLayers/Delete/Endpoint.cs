using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.Delete;

/// <summary>Deletes an own colour layer with everything in it (roadmap 0044.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<DeleteColorLayerRequest, EmptyResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("{id:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces(204).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Deletes the layer with its styles, tags and rules. Only the creator.");
    }

    public override async Task HandleAsync(DeleteColorLayerRequest req, CancellationToken ct)
    {
        var result = await _service.DeleteLayerAsync(UserId, req.Id, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.NoContentAsync(ct);
    }
}
