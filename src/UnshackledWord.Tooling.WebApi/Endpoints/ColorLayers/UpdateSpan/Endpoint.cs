using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.UpdateSpan;

/// <summary>Changes a reader tag of an own colour layer (roadmap 0044.4).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<UpdateColorSpanRequest, ColorChapterResponse>
{
    private readonly ColorChapterService _service;

    public Endpoint(ColorChapterService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("{id:int}/spans/{spanId:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorChapterResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Changes the style of a reader tag and, with `verses`, its words; answers with the chapter.");
    }

    public override async Task HandleAsync(UpdateColorSpanRequest req, CancellationToken ct) =>
        await SendSpanAsync(await _service.UpdateAsync(Viewer, req, ct), StatusCodes.Status200OK, ct);
}

public sealed class Validator : Validator<UpdateColorSpanRequest>
{
    public Validator()
    {
        Include(new UpdateColorSpanRequestValidator());
    }
}
