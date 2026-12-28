using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.Create;

/// <summary>Creates a colour layer of the signed-in user (roadmap 0044.3).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<CreateColorLayerRequest, ColorLayerResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorLayerResponse>(201).ProducesProblem(400));
        Summary(s => s.Summary = "Creates a public CC0 colour layer; `cc0: true` is required. At most 20 layers per user.");
    }

    public override async Task HandleAsync(CreateColorLayerRequest req, CancellationToken ct)
    {
        var result = await _service.CreateLayerAsync(UserId, req, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.ResponseAsync((await _service.GetAsync(Viewer, result.Id, ct))!, StatusCodes.Status201Created, ct);
    }
}

public sealed class Validator : Validator<CreateColorLayerRequest>
{
    public Validator()
    {
        Include(new CreateColorLayerRequestValidator());
    }
}
