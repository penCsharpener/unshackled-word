using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.CreateSpan;

/// <summary>Adds a reader tag to an own colour layer (roadmap 0044.4).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<CreateColorSpanRequest, ColorChapterResponse>
{
    private readonly ColorChapterService _service;

    public Endpoint(ColorChapterService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("{id:int}/spans");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorChapterResponse>(201).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Tags selected German words (per verse the positions of chapterWords at `level`) and answers with the chapter. The server computes the source words.");
    }

    public override async Task HandleAsync(CreateColorSpanRequest req, CancellationToken ct) =>
        await SendSpanAsync(await _service.CreateAsync(Viewer, req, ct), StatusCodes.Status201Created, ct);
}

public sealed class Validator : Validator<CreateColorSpanRequest>
{
    public Validator()
    {
        Include(new CreateColorSpanRequestValidator());
    }
}
