using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.List;

/// <summary>All colour layers the caller may see (roadmap 0044.3). Public.</summary>
public sealed class Endpoint : ColorLayerEndpoint<EmptyRequest, ColorLayersResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Description(b => b.Produces<ColorLayersResponse>(200));
        Summary(s => s.Summary = "Colour layers with their styles and number of tags, by name. The author name only for signed-in callers; hidden layers only for their creator and maintainers.");
    }

    public override async Task HandleAsync(EmptyRequest req, CancellationToken ct)
    {
        NoStore();
        await Send.OkAsync(await _service.ListAsync(Viewer, ct), ct);
    }
}
