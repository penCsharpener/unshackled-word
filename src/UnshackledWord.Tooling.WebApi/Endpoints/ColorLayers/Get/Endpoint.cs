using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.Get;

/// <summary>One colour layer with its styles (roadmap 0044.3). Public.</summary>
public sealed class Endpoint : ColorLayerEndpoint<GetColorLayerRequest, ColorLayerResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("{id:int}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Description(b => b.Produces<ColorLayerResponse>(200).ProducesProblem(404));
        Summary(s => s.Summary = "One colour layer with its styles. 404 also for a hidden layer the caller may not see.");
    }

    public override async Task HandleAsync(GetColorLayerRequest req, CancellationToken ct)
    {
        NoStore();
        if (await _service.GetAsync(Viewer, req.Id, ct) is { } layer)
        {
            await Send.OkAsync(layer, ct);

            return;
        }

        await SendRefusalAsync(new ColorWriteResult(ColorWriteStatus.NotFound), ct);
    }
}
