using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.Get;

/// <summary>One word group with its Strong's numbers (roadmap 0045.1). Public.</summary>
public sealed class Endpoint : Endpoint<ColorGroupIdRequest, ColorGroupResponse>
{
    private readonly ColorGroupService _service;

    public Endpoint(ColorGroupService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("{id:int}");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Description(b => b.Produces<ColorGroupResponse>(200).ProducesProblem(404));
        Summary(s => s.Summary = "One word group with its Strong's numbers.");
    }

    public override async Task HandleAsync(ColorGroupIdRequest req, CancellationToken ct)
    {
        if (await _service.GetAsync(req.Id, ct) is not { } group)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.OkAsync(group, ct);
    }
}
