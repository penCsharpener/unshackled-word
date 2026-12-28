using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers.CreateBulkTag;

/// <summary>Adds a rule to an own colour layer (roadmap 0044.8).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<CreateColorBulkTagRequest, ColorLayerResponse>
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
        Post("{id:int}/bulkTags");
        Group<RouteGroupConfig>();
        Description(b => b.Produces<ColorLayerResponse>(201).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Adds a rule to an own colour layer; answers with the layer. Creator only.");
    }

    public override async Task HandleAsync(CreateColorBulkTagRequest req, CancellationToken ct)
    {
        NoStore();
        var result = await _rules.CreateAsync(UserId, req, ct);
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

        await Send.ResponseAsync((await _layers.GetAsync(Viewer, req.Id, ct))!, StatusCodes.Status201Created, ct);
    }
}

public sealed class Validator : Validator<CreateColorBulkTagRequest>
{
    public Validator()
    {
        Include(new CreateColorBulkTagRequestValidator());
    }
}
