using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.DeleteSpan;

/// <summary>Removes a reader tag of an own colour layer (roadmap 0044.4).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<DeleteColorSpanRequest, ColorChapterResponse>
{
    private readonly ColorChapterService _service;

    public Endpoint(ColorChapterService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("{id:int}/spans/{spanId:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorChapterResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Deletes a reader tag and answers with its chapter at `level`.");
    }

    public override async Task HandleAsync(DeleteColorSpanRequest req, CancellationToken ct) =>
        await SendSpanAsync(await _service.DeleteAsync(Viewer, req, ct), StatusCodes.Status200OK, ct);
}

public sealed class Validator : Validator<DeleteColorSpanRequest>
{
    public Validator()
    {
        Include(new DeleteColorSpanRequestValidator());
    }
}
