using FastEndpoints;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.Delete;

/// <summary>Deletes a word group no rule uses (roadmap 0045.1). Maintainers only.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<ColorGroupIdRequest>
{
    private readonly ColorGroupService _service;

    public Endpoint(ColorGroupService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Delete("{id:int}");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces(204).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409));
        Summary(s => s.Summary = "Deletes a word group; 409 while a rule uses it. Maintainers only.");
    }

    public override async Task HandleAsync(ColorGroupIdRequest req, CancellationToken ct)
    {
        switch (await _service.DeleteAsync(req.Id, ct))
        {
            case ColorWriteStatus.NotFound:
                await Send.NotFoundAsync(ct);
                break;
            case ColorWriteStatus.InUse:
                AddError("A rule uses this group.");
                await Send.ErrorsAsync(StatusCodes.Status409Conflict, ct);
                break;
            default:
                await Send.NoContentAsync(ct);
                break;
        }
    }
}
