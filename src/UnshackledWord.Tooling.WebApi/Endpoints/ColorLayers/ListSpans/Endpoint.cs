using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.ListSpans;

/// <summary>The reader tags of a layer for the tab "Markierungen" (roadmap 0044.6). Public, as the layer itself.</summary>
public sealed class Endpoint : ColorLayerEndpoint<ListColorSpansRequest, ColorSpanListResponse>
{
    private readonly ColorChapterService _service;

    public Endpoint(ColorChapterService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Get("{id:int}/spans");
        Group<RouteGroupConfig>();
        AllowAnonymous();
        Description(b => b.Produces<ColorSpanListResponse>(200).ProducesProblem(400).ProducesProblem(404));
        Summary(s => s.Summary = "One page of the reader tags of a layer, and the tags and exceptions that no longer match the text.");
    }

    public override async Task HandleAsync(ListColorSpansRequest req, CancellationToken ct)
    {
        NoStore();
        if (await _service.ListSpansAsync(Viewer, req, ct) is { } response)
        {
            await Send.OkAsync(response, ct);

            return;
        }

        await SendRefusalAsync(new ColorWriteResult(ColorWriteStatus.NotFound), ct);
    }
}

public sealed class Validator : Validator<ListColorSpansRequest>
{
    public Validator()
    {
        Include(new ListColorSpansRequestValidator());
    }
}
