using System.Security.Claims;
using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.Update;

/// <summary>Changes a word group (roadmap 0045.1). Maintainers only.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<UpdateColorGroupRequest, ColorGroupResponse>
{
    private readonly ColorGroupService _service;

    public Endpoint(ColorGroupService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Put("{id:int}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<ColorGroupResponse>(200).ProducesProblem(400).ProducesProblem(403).ProducesProblem(404));
        Summary(s => s.Summary = "Replaces name, description and Strong's numbers of a word group. Maintainers only.");
    }

    public override async Task HandleAsync(UpdateColorGroupRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (await _service.UpdateAsync(userId, req, ct) == ColorWriteStatus.NotFound)
        {
            await Send.NotFoundAsync(ct);

            return;
        }

        await Send.OkAsync((await _service.GetAsync(req.Id, ct))!, ct);
    }
}

public sealed class Validator : Validator<UpdateColorGroupRequest>
{
    public Validator()
    {
        Include(new SaveColorGroupRequestValidator());
    }
}
