using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.DeleteStyle;

/// <summary>Deletes a style of an own colour layer (roadmap 0044.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<DeleteColorStyleRequest, EmptyResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("{id:int}/styles/{styleId:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces(204).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).Produces<ColorStyleInUseResponse>(409));
        Summary(s => s.Summary = "Deletes a style. One in use needs `moveTo` (another style of the layer takes over its tags and rules) or `withTags=true` (they are deleted too), else 409 with the counts.");
    }

    public override async Task HandleAsync(DeleteColorStyleRequest req, CancellationToken ct)
    {
        var result = await _service.DeleteStyleAsync(UserId, req, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.NoContentAsync(ct);
    }
}

public sealed class Validator : Validator<DeleteColorStyleRequest>
{
    public Validator()
    {
        Include(new DeleteColorStyleRequestValidator());
    }
}
