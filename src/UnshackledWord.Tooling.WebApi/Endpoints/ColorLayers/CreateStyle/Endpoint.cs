using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.CreateStyle;

/// <summary>Adds a style to an own colour layer (roadmap 0044.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<CreateColorStyleRequest, ColorLayerResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("{id:int}/styles");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorLayerResponse>(201).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Adds a style with at least one mark and answers with the layer. Colours: yellow, orange, red, pink, purple, blue, teal, green, brown, grey. At most 30 styles per layer.");
    }

    public override async Task HandleAsync(CreateColorStyleRequest req, CancellationToken ct)
    {
        var result = await _service.CreateStyleAsync(UserId, req, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.ResponseAsync((await _service.GetAsync(Viewer, req.Id, ct))!, StatusCodes.Status201Created, ct);
    }
}

public sealed class Validator : Validator<CreateColorStyleRequest>
{
    public Validator()
    {
        Include(new SaveColorStyleRequestValidator());
    }
}
