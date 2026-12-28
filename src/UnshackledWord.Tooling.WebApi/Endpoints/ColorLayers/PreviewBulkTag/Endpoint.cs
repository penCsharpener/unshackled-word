using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.PreviewBulkTag;

/// <summary>What a rule hits, saved or not (roadmap 0044.8). Writes nothing.</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<PreviewColorBulkTagRequest, ColorBulkTagPreviewResponse>
{
    private readonly ColorBulkTagService _service;

    public Endpoint(ColorBulkTagService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("bulkTags/preview");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorBulkTagPreviewResponse>(200).ProducesProblem(400).ProducesProblem(404));
        Summary(s => s.Summary = "Counts of source and German words per testament and Strong's number, and one page of occurrences.");
    }

    public override async Task HandleAsync(PreviewColorBulkTagRequest req, CancellationToken ct)
    {
        NoStore();
        if (await _service.PreviewAsync(Viewer, req, ct) is { } response)
        {
            await Send.OkAsync(response, ct);

            return;
        }

        await SendRefusalAsync(new ColorWriteResult(ColorWriteStatus.NotFound), ct);
    }
}

public sealed class Validator : Validator<PreviewColorBulkTagRequest>
{
    public Validator()
    {
        Include(new PreviewColorBulkTagRequestValidator());
    }
}
