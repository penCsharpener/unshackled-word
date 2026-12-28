using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.UpdateBulkTag;

/// <summary>Changes style and targets of a rule (roadmap 0044.8).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<UpdateColorBulkTagRequest, ColorLayerResponse>
{
    private readonly ColorBulkTagService _rules;
    private readonly ColorLayerService _layers;

    public Endpoint(ColorBulkTagService rules, ColorLayerService layers)
    {
        _rules = rules;
        _layers = layers;
    }

    public override void Configure()
    {
        Put("{id:int}/bulkTags/{tagId:int}");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorLayerResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Changes style and targets of a rule; answers with the layer. Creator only.");
    }

    public override async Task HandleAsync(UpdateColorBulkTagRequest req, CancellationToken ct)
    {
        NoStore();
        var result = await _rules.UpdateAsync(UserId, req, ct);
        if (result.Error is { } error)
        {
            AddError(error);
            await Send.ErrorsAsync(StatusCodes.Status400BadRequest, ct);

            return;
        }

        if (result.Write.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result.Write, ct);

            return;
        }

        await Send.ResponseAsync((await _layers.GetAsync(Viewer, req.Id, ct))!, StatusCodes.Status200OK, ct);
    }
}

public sealed class Validator : Validator<UpdateColorBulkTagRequest>
{
    public Validator()
    {
        Include(new SaveColorBulkTagRequestValidator());
    }
}
