using FastEndpoints;
using System.Security.Claims;
using UnshackledWord.Application.Features.ColorLayers;
using UnshackledWord.Application.Features.Auth;
using UnshackledWord.Domain.WebApi.ColorLayers;
using UnshackledWord.Tooling.WebApi.Auth;

namespace UnshackledWord.Tooling.WebApi.Endpoints.ColorGroups.Create;

/// <summary>Adds a word group (roadmap 0045.1). Maintainers only.</summary>
[RequiresLogin]
public sealed class Endpoint : Endpoint<SaveColorGroupRequest, ColorGroupResponse>
{
    private readonly ColorGroupService _service;

    public Endpoint(ColorGroupService service)
    {
        _service = service;
    }

    public override void Configure()
    {
        Post("");
        Group<RouteGroupConfig>();
        Roles(AppRoles.Admin, AppRoles.Maintainer);
        Description(b => b.Produces<ColorGroupResponse>(201).ProducesProblem(400).ProducesProblem(403));
        Summary(s => s.Summary = "Adds a word group and answers with it. Maintainers only.");
    }

    public override async Task HandleAsync(SaveColorGroupRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var id = await _service.CreateAsync(userId, req, ct);

        await Send.ResponseAsync((await _service.GetAsync(id, ct))!, StatusCodes.Status201Created, ct);
    }
}

public sealed class Validator : Validator<SaveColorGroupRequest>
{
    public Validator()
    {
        Include(new SaveColorGroupRequestValidator());
    }
}
