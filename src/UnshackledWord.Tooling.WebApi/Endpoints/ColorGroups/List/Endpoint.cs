using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.List;

/// <summary>All word groups (roadmap 0045.1). Public.</summary>
public sealed class Endpoint : Endpoint<EmptyRequest, ColorGroupsResponse>
{
    private readonly ColorGroupService _service;

    public Endpoint(ColorGroupService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Description(b => b.Produces<ColorGroupsResponse>(200));
        Summary(s => s.Summary = "All word groups by name, with their number of Strong's numbers and of rules that use them.");
    }

    public override async Task HandleAsync(EmptyRequest req, CancellationToken ct) => await Send.OkAsync(await _service.ListAsync(ct), ct);
}
