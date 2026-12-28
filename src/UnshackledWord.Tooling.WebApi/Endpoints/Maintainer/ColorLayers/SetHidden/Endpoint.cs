using FastEndpoints;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;
using UnshackledWord.Tooling.WebApi.Endpoints.ColorLayers;

namespace UnshackledWord.Tooling.WebApi.Endpoints.Maintainer.ColorLayers.SetHidden;

/// <summary>Hides or shows a colour layer (roadmap 0044.11).</summary>
[RequiresLogin]
public sealed class Endpoint : ColorLayerEndpoint<SetColorLayerHiddenRequest, ColorLayerResponse>
{
    private readonly ColorLayerService _service;

    public Endpoint(ColorLayerService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("colorLayers/{id:int}/hidden");
        Group<Maintainer.RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<ColorLayerResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Hides a colour layer from everybody but its creator and maintainers (needs a reason), or shows it again. Written to the admin log.");
    }

    public override async Task HandleAsync(SetColorLayerHiddenRequest req, CancellationToken ct)
    {
        NoStore();
        var result = await _service.SetHiddenAsync(UserId, req, ct);
        if (result.Status != ColorWriteStatus.Ok)
        {
            await SendRefusalAsync(result, ct);

            return;
        }

        await Send.ResponseAsync((await _service.GetAsync(Viewer, result.Id, ct))!, StatusCodes.Status200OK, ct);
    }
}

public sealed class Validator : Validator<SetColorLayerHiddenRequest>
{
    public Validator()
    {
        Include(new SetColorLayerHiddenRequestValidator());
    }
}
